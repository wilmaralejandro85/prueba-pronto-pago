using System.Data;
using Microsoft.Data.SqlClient;
using ProntoPago.Domain;

namespace ProntoPago.Infrastructure.Persistence;

public sealed record ConfirmResult(bool Success, int StatusCode, string Code, string Message, object? Data = null);

public sealed class ConfirmNegotiationService
{
    private readonly string _connectionString;
    private readonly IClock _clock;

    public ConfirmNegotiationService(string connectionString, IClock clock)
    {
        _connectionString = connectionString;
        _clock = clock;
    }

    public async Task<ConfirmResult> ConfirmAsync(
        Guid negotiationId,
        string supplierId,
        string actorId,
        string correlationId,
        CancellationToken ct = default)
    {
        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        try
        {
            var getNeg = new SqlCommand("""
                SELECT supplier_id, payer_id, status, value_date, quoted_expires_at, total_face_amount
                FROM dbo.negotiations WITH (UPDLOCK, ROWLOCK)
                WHERE id = @id;
            """, conn, tx);
            getNeg.Parameters.AddWithValue("@id", negotiationId);

            string? dbSupplierId = null, payerId = null, status = null;
            DateOnly valueDate = default;
            DateTimeOffset expiresAt = default;
            decimal totalFace = 0m;

            await using (var r = await getNeg.ExecuteReaderAsync(ct))
            {
                if (!await r.ReadAsync(ct))
                    return new ConfirmResult(false, 404, "NOT_FOUND", "Negociación no encontrada.");

                dbSupplierId = r.GetString(0);
                payerId = r.GetString(1);
                status = r.GetString(2);
                valueDate = DateOnly.FromDateTime(r.GetDateTime(3));
                expiresAt = r.GetDateTimeOffset(4);
                totalFace = r.GetDecimal(5);
            }

            if (dbSupplierId != supplierId)
                return new ConfirmResult(false, 404, "NOT_FOUND", "Negociación no encontrada.");

            if (status != "QUOTED")
                return new ConfirmResult(false, 409, "INVALID_TRANSITION", $"No se puede confirmar desde {status}.");

            if (_clock.UtcNow > expiresAt || _clock.Today != valueDate)
            {
                var expCmd = new SqlCommand("""
                    UPDATE dbo.negotiations SET status = 'EXPIRED', updated_at = @now WHERE id = @id;
                    INSERT INTO dbo.audit_events (entity_type, entity_id, from_state, to_state, actor_role, actor_id, correlation_id, created_at)
                    VALUES ('NEGOTIATION', @idStr, 'QUOTED', 'EXPIRED', 'SYSTEM', 'system', @corr, @now);
                """, conn, tx);
                expCmd.Parameters.AddWithValue("@id", negotiationId);
                expCmd.Parameters.AddWithValue("@idStr", negotiationId.ToString());
                expCmd.Parameters.AddWithValue("@corr", correlationId);
                expCmd.Parameters.AddWithValue("@now", _clock.UtcNow);
                await expCmd.ExecuteNonQueryAsync(ct);
                await tx.CommitAsync(ct);

                return new ConfirmResult(false, 409, "QUOTE_EXPIRED", "La cotización ha vencido.");
            }

            var lockPayer = new SqlCommand("""
                SELECT credit_limit, reserved_amount, used_amount
                FROM dbo.payers WITH (UPDLOCK, ROWLOCK)
                WHERE id = @payerId;
            """, conn, tx);
            lockPayer.Parameters.AddWithValue("@payerId", payerId);

            decimal limit = 0m, reserved = 0m, used = 0m;
            await using (var r = await lockPayer.ExecuteReaderAsync(ct))
            {
                if (!await r.ReadAsync(ct))
                    return new ConfirmResult(false, 404, "PAYER_NOT_FOUND", "Pagador no encontrado.");
                limit = r.GetDecimal(0);
                reserved = r.GetDecimal(1);
                used = r.GetDecimal(2);
            }

            if ((limit - reserved - used) < totalFace)
            {
                await tx.RollbackAsync(ct);
                return new ConfirmResult(false, 409, "INSUFFICIENT_CREDIT", "Cupo insuficiente para confirmar el lote.");
            }

            var reserveCmd = new SqlCommand("""
                UPDATE dbo.payers
                SET reserved_amount = reserved_amount + @amount
                WHERE id = @payerId;

                UPDATE i
                SET i.active_negotiation_id = @id
                FROM dbo.invoices i
                INNER JOIN dbo.negotiation_items ni ON ni.invoice_id = i.id
                WHERE ni.negotiation_id = @id AND i.status = 'AVAILABLE' AND i.active_negotiation_id IS NULL;

                UPDATE dbo.negotiations
                SET status = 'CONFIRMED', updated_at = @now
                WHERE id = @id;

                INSERT INTO dbo.audit_events (entity_type, entity_id, from_state, to_state, credit_delta_reserved, actor_role, actor_id, correlation_id, created_at)
                VALUES ('NEGOTIATION', @idStr, 'QUOTED', 'CONFIRMED', @amount, 'SUPPLIER', @actorId, @corr, @now);
            """, conn, tx);
            reserveCmd.Parameters.AddWithValue("@payerId", payerId);
            reserveCmd.Parameters.AddWithValue("@amount", totalFace);
            reserveCmd.Parameters.AddWithValue("@id", negotiationId);
            reserveCmd.Parameters.AddWithValue("@idStr", negotiationId.ToString());
            reserveCmd.Parameters.AddWithValue("@actorId", actorId);
            reserveCmd.Parameters.AddWithValue("@corr", correlationId);
            reserveCmd.Parameters.AddWithValue("@now", _clock.UtcNow);
            await reserveCmd.ExecuteNonQueryAsync(ct);

            await tx.CommitAsync(ct);
            return new ConfirmResult(true, 200, "CONFIRMED", "Negociación confirmada y cupo reservado.",
                new { id = negotiationId, status = "CONFIRMED", reservedAmount = totalFace });
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }
}