using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ProntoPago.Domain;
using ProntoPago.Domain.Treasury;

namespace ProntoPago.Infrastructure.Treasury;

public sealed class DisbursementWorker : BackgroundService
{
    private readonly string _connectionString;
    private readonly ITreasuryGateway _treasury;
    private readonly TreasuryOptions _options;
    private readonly IClock _clock;
    private readonly ILogger<DisbursementWorker> _logger;

    public DisbursementWorker(
        string connectionString,
        ITreasuryGateway treasury,
        TreasuryOptions options,
        IClock clock,
        ILogger<DisbursementWorker> logger)
    {
        _connectionString = connectionString;
        _treasury = treasury;
        _options = options;
        _clock = clock;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessNextBatchAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Error en ciclo del worker de desembolso.");
            }

            await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
        }
    }

    private async Task ProcessNextBatchAsync(CancellationToken ct)
    {
        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        List<(Guid Id, string PayerId, decimal TotalNet, string? PaymentRef)> candidates = [];

        await using (var tx = (SqlTransaction)await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct))
        {
            var claimCmd = new SqlCommand("""
    DECLARE @claimed TABLE (
        id UNIQUEIDENTIFIER,
        payer_id NVARCHAR(50),
        total_net_amount DECIMAL(18,2),
        payment_reference NVARCHAR(100)
    );

    ;WITH cte AS (
        SELECT TOP (5) id, payer_id, total_net_amount, payment_reference
        FROM dbo.negotiations WITH (UPDLOCK, ROWLOCK, READPAST)
        WHERE status = 'CONFIRMED'
        ORDER BY created_at
    )
    UPDATE n
    SET n.status = 'DISBURSING',
        n.payment_reference = COALESCE(n.payment_reference, CONCAT('PAY-', CONVERT(NVARCHAR(36), n.id))),
        n.updated_at = @now
    OUTPUT inserted.id, inserted.payer_id, inserted.total_net_amount, inserted.payment_reference
    INTO @claimed
    FROM dbo.negotiations n
    INNER JOIN cte ON cte.id = n.id;

    SELECT id, payer_id, total_net_amount, payment_reference FROM @claimed;
""", conn, tx);
            claimCmd.Parameters.AddWithValue("@now", _clock.UtcNow);

            await using var reader = await claimCmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                candidates.Add((
                    reader.GetGuid(0),
                    reader.GetString(1),
                    reader.GetDecimal(2),
                    reader.IsDBNull(3) ? null : reader.GetString(3)));
            }
            await reader.CloseAsync();

            foreach (var item in candidates)
            {
                var auditCmd = new SqlCommand("""
                    INSERT INTO dbo.audit_events (entity_type, entity_id, from_state, to_state, actor_role, actor_id, correlation_id, created_at)
                    VALUES ('NEGOTIATION', @id, 'CONFIRMED', 'DISBURSING', 'SYSTEM', 'worker', @corr, @now);
                """, conn, tx);
                auditCmd.Parameters.AddWithValue("@id", item.Id.ToString());
                auditCmd.Parameters.AddWithValue("@corr", Guid.NewGuid().ToString("N"));
                auditCmd.Parameters.AddWithValue("@now", _clock.UtcNow);
                await auditCmd.ExecuteNonQueryAsync(ct);
            }

            await tx.CommitAsync(ct);
        }

        foreach (var neg in candidates)
        {
            var paymentRef = neg.PaymentRef ?? $"PAY-{neg.Id}";
            TreasuryPaymentResult? finalResult = null;

            for (var attempt = 1; attempt <= 3; attempt++)
            {
                var result = await _treasury.DisburseAsync(neg.Id, paymentRef, neg.TotalNet, attempt, ct);

                if (result.Outcome == TreasuryOutcome.AmbiguousTimeout)
                {
                    var queried = await _treasury.QueryStatusAsync(paymentRef, ct);
                    result = new TreasuryPaymentResult(queried, paymentRef, "Estado resuelto tras timeout.");
                }

                finalResult = result;
                if (result.Outcome is TreasuryOutcome.Paid or TreasuryOutcome.PermanentRejection)
                {
                    break;
                }

                if (attempt < 3)
                {
                    var delay = TimeSpan.FromSeconds(Math.Max(1, _options.RetryDelaySeconds) * attempt);
                    await Task.Delay(delay, ct);
                }
            }

            if (finalResult?.Outcome == TreasuryOutcome.Paid)
            {
                await MarkDisbursedAsync(neg.Id, neg.PayerId, neg.TotalNet, paymentRef, ct);
            }
            else
            {
                await MarkFailedAsync(neg.Id, paymentRef, finalResult?.Message ?? "Fallo de desembolso.", ct);
            }
        }
    }

    private async Task MarkDisbursedAsync(Guid id, string payerId, decimal netAmount, string paymentRef, CancellationToken ct)
    {
        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        var cmd = new SqlCommand("""
            DECLARE @face DECIMAL(18,2);
            SELECT @face = total_face_amount FROM dbo.negotiations WITH (UPDLOCK, ROWLOCK) WHERE id = @id;

            UPDATE dbo.payers WITH (UPDLOCK, ROWLOCK)
            SET reserved_amount = reserved_amount - @face,
                used_amount = used_amount + @face
            WHERE id = @payerId;

            UPDATE i
            SET i.status = 'NEGOTIATED'
            FROM dbo.invoices i
            INNER JOIN dbo.negotiation_items ni ON ni.invoice_id = i.id
            WHERE ni.negotiation_id = @id;

            UPDATE dbo.negotiations
            SET status = 'DISBURSED', payment_reference = @ref, updated_at = @now
            WHERE id = @id;

            INSERT INTO dbo.audit_events (entity_type, entity_id, from_state, to_state, credit_delta_reserved, credit_delta_used, actor_role, actor_id, correlation_id, created_at)
            VALUES ('NEGOTIATION', @idStr, 'DISBURSING', 'DISBURSED', -@face, @face, 'SYSTEM', 'worker', @corr, @now);
        """, conn, tx);
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@idStr", id.ToString());
        cmd.Parameters.AddWithValue("@payerId", payerId);
        cmd.Parameters.AddWithValue("@ref", paymentRef);
        cmd.Parameters.AddWithValue("@corr", Guid.NewGuid().ToString("N"));
        cmd.Parameters.AddWithValue("@now", _clock.UtcNow);
        await cmd.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
    }

    private async Task MarkFailedAsync(Guid id, string paymentRef, string reason, CancellationToken ct)
    {
        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        var cmd = new SqlCommand("""
            UPDATE dbo.negotiations
            SET status = 'DISBURSEMENT_FAILED', payment_reference = @ref, updated_at = @now
            WHERE id = @id;

            INSERT INTO dbo.audit_events (entity_type, entity_id, from_state, to_state, actor_role, actor_id, correlation_id, created_at)
            VALUES ('NEGOTIATION', @idStr, 'DISBURSING', 'DISBURSEMENT_FAILED', 'SYSTEM', 'worker', @corr, @now);
        """, conn, null);
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@idStr", id.ToString());
        cmd.Parameters.AddWithValue("@ref", paymentRef);
        cmd.Parameters.AddWithValue("@corr", Guid.NewGuid().ToString("N"));
        cmd.Parameters.AddWithValue("@now", _clock.UtcNow);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}