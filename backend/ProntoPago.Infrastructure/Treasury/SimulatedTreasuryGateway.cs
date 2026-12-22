using Microsoft.Data.SqlClient;
using ProntoPago.Domain.Treasury;

namespace ProntoPago.Infrastructure.Treasury;

public sealed class SimulatedTreasuryGateway : ITreasuryGateway
{
    private readonly string _connectionString;
    private readonly TreasuryOptions _options;

    public SimulatedTreasuryGateway(string connectionString, TreasuryOptions options)
    {
        _connectionString = connectionString;
        _options = options;
    }

    public async Task<TreasuryPaymentResult> DisburseAsync(
        Guid negotiationId,
        string paymentReference,
        decimal amount,
        int attemptNumber,
        CancellationToken ct = default)
    {
        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        var mode = (_options.Mode ?? "OK").Trim().ToUpperInvariant();

        // Si ya existe un pago registrado con esa referencia, no duplicar cobro
        var checkCmd = new SqlCommand("""
            SELECT status FROM dbo.treasury_payments WHERE payment_reference = @ref;
        """, conn);
        checkCmd.Parameters.AddWithValue("@ref", paymentReference);
        var existingStatus = await checkCmd.ExecuteScalarAsync(ct) as string;
        if (existingStatus == "PAID")
        {
            return new TreasuryPaymentResult(TreasuryOutcome.Paid, paymentReference, "Pago ya registrado en tesorería.");
        }

        switch (mode)
        {
            case "PERMANENT_REJECTION":
                await UpsertPaymentAsync(conn, negotiationId, paymentReference, mode, attemptNumber, "REJECTED", ct);
                return new TreasuryPaymentResult(TreasuryOutcome.PermanentRejection, paymentReference, "Rechazo permanente de tesorería.");

            case "TRANSIENT_ERROR":
                if (attemptNumber <= _options.TransientFailuresBeforeSuccess)
                {
                    await UpsertPaymentAsync(conn, negotiationId, paymentReference, mode, attemptNumber, "FAILED_TRANSIENT", ct);
                    return new TreasuryPaymentResult(TreasuryOutcome.TransientFailure, paymentReference, $"Fallo transitorio en intento {attemptNumber}.");
                }
                await UpsertPaymentAsync(conn, negotiationId, paymentReference, mode, attemptNumber, "PAID", ct);
                return new TreasuryPaymentResult(TreasuryOutcome.Paid, paymentReference, "Pago completado tras reintentos.");

            case "TIMEOUT_AFTER_SUCCESS":
                if (attemptNumber == 1)
                {
                    // Simula que tesorería sí cobró pero no respondió a tiempo
                    await UpsertPaymentAsync(conn, negotiationId, paymentReference, mode, attemptNumber, "PAID", ct);
                    return new TreasuryPaymentResult(TreasuryOutcome.AmbiguousTimeout, paymentReference, "Timeout posterior al cobro.");
                }
                return new TreasuryPaymentResult(TreasuryOutcome.Paid, paymentReference, "Pago confirmado en consulta de estado.");

            default:
                await UpsertPaymentAsync(conn, negotiationId, paymentReference, "OK", attemptNumber, "PAID", ct);
                return new TreasuryPaymentResult(TreasuryOutcome.Paid, paymentReference, "Desembolso exitoso.");
        }
    }

    public async Task<TreasuryOutcome> QueryStatusAsync(string paymentReference, CancellationToken ct = default)
    {
        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        var cmd = new SqlCommand("""
            SELECT status FROM dbo.treasury_payments WHERE payment_reference = @ref;
        """, conn);
        cmd.Parameters.AddWithValue("@ref", paymentReference);
        var status = await cmd.ExecuteScalarAsync(ct) as string;

        return status switch
        {
            "PAID" => TreasuryOutcome.Paid,
            "REJECTED" => TreasuryOutcome.PermanentRejection,
            _ => TreasuryOutcome.TransientFailure
        };
    }

    private static async Task UpsertPaymentAsync(
        SqlConnection conn,
        Guid negotiationId,
        string paymentReference,
        string mode,
        int attempts,
        string status,
        CancellationToken ct)
    {
        var cmd = new SqlCommand("""
            MERGE dbo.treasury_payments AS target
            USING (SELECT @ref AS payment_reference) AS src
            ON target.payment_reference = src.payment_reference
            WHEN MATCHED THEN
                UPDATE SET attempts = @attempts, status = @status, executed_at = SYSDATETIMEOFFSET()
            WHEN NOT MATCHED THEN
                INSERT (payment_reference, negotiation_id, mode_used, attempts, status, executed_at)
                VALUES (@ref, @negId, @mode, @attempts, @status, SYSDATETIMEOFFSET());
        """, conn);
        cmd.Parameters.AddWithValue("@ref", paymentReference);
        cmd.Parameters.AddWithValue("@negId", negotiationId);
        cmd.Parameters.AddWithValue("@mode", mode);
        cmd.Parameters.AddWithValue("@attempts", attempts);
        cmd.Parameters.AddWithValue("@status", status);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}