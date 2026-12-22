using System.Data;
using Microsoft.Data.SqlClient;
using ProntoPago.Domain;

namespace ProntoPago.Infrastructure.Persistence;

public sealed record QuoteItemInput(string InvoiceId);

public sealed record QuoteResult(
    Guid NegotiationId,
    string Status,
    string PayerId,
    DateOnly ValueDate,
    DateTimeOffset ExpiresAt,
    decimal TotalFaceAmount,
    decimal TotalDiscount,
    decimal TotalCommission,
    decimal TotalNetAmount
);

public sealed class QuoteNegotiationService
{
    private readonly string _connectionString;
    private readonly IClock _clock;

    public QuoteNegotiationService(string connectionString, IClock clock)
    {
        _connectionString = connectionString;
        _clock = clock;
    }

    public async Task<QuoteResult> CreateQuoteAsync(
        string supplierId,
        IReadOnlyCollection<string> invoiceIds,
        string correlationId,
        CancellationToken ct = default)
    {
        if (invoiceIds.Count == 0)
            throw new InvalidOperationException("EMPTY_INVOICES: Debes enviar al menos una factura.");

        var now = _clock.UtcNow;
        var valueDate = InvoiceCalculator.GetValueDate(DateOnly.FromDateTime(now.Date));
        var expiresAt = now.AddMinutes(15);

        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        var distinctIds = invoiceIds.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var paramNames = distinctIds.Select((_, i) => $"@p{i}").ToList();

        var sql = $"""
            SELECT id, payer_id, face_amount, due_date, status, active_negotiation_id
            FROM dbo.invoices WITH (UPDLOCK, ROWLOCK)
            WHERE supplier_id = @supplierId
              AND id IN ({string.Join(",", paramNames)});
        """;

        var cmd = new SqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("@supplierId", supplierId);
        for (var i = 0; i < distinctIds.Count; i++)
            cmd.Parameters.AddWithValue(paramNames[i], distinctIds[i]);

        var rows = new List<(string Id, string PayerId, decimal Face, DateOnly Due, string Status, Guid? ActiveNeg)>();
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            while (await r.ReadAsync(ct))
            {
                rows.Add((
                    r.GetString(0),
                    r.GetString(1),
                    r.GetDecimal(2),
                    DateOnly.FromDateTime(r.GetDateTime(3)),
                    r.GetString(4),
                    r.IsDBNull(5) ? null : r.GetGuid(5)));
            }
        }

        if (rows.Count != distinctIds.Count)
            throw new InvalidOperationException("INVOICE_NOT_FOUND: Una o más facturas no existen o no pertenecen al proveedor.");

        var payerIds = rows.Select(x => x.PayerId).Distinct().ToList();
        if (payerIds.Count > 1)
            throw new InvalidOperationException("MULTIPLE_PAYERS: Todas las facturas de una negociación deben ser del mismo pagador.");

        foreach (var row in rows)
        {
            if (row.ActiveNeg is not null)
                throw new InvalidOperationException($"INVOICE_IN_ACTIVE_NEGOTIATION: La factura {row.Id} ya está en una negociación activa.");
            if (row.Status == "NEGOTIATED")
                throw new InvalidOperationException($"INVOICE_ALREADY_NEGOTIATED: La factura {row.Id} ya fue negociada.");
        }

       // Cálculo con InvoiceCalculator
decimal totalFace = 0m, totalDiscount = 0m, totalCommission = 0m, totalNet = 0m;
var itemsToInsert = new List<(string Id, decimal Face, int Days, decimal Discount, decimal Commission, decimal Net)>();

foreach (var row in rows)
{
    var calc = InvoiceCalculator.Calculate(valueDate, row.Face, row.Due);

    totalFace += row.Face;
    totalDiscount += calc.Discount;
    totalCommission += calc.Commission;
    totalNet += calc.NetAmount;
    itemsToInsert.Add((row.Id, row.Face, calc.TermDays, calc.Discount, calc.Commission, calc.NetAmount));
}

        var negId = Guid.NewGuid();
        var payerId = payerIds[0];

        var insertNeg = new SqlCommand("""
            INSERT INTO dbo.negotiations
                (id, supplier_id, payer_id, status, value_date, quoted_expires_at,
                 total_face_amount, total_discount, total_commission, total_net_amount,
                 created_at, updated_at)
            VALUES
                (@id, @supplierId, @payerId, 'QUOTED', @valueDate, @expiresAt,
                 @face, @discount, @commission, @net,
                 @now, @now);
        """, conn, tx);
        insertNeg.Parameters.AddWithValue("@id", negId);
        insertNeg.Parameters.AddWithValue("@supplierId", supplierId);
        insertNeg.Parameters.AddWithValue("@payerId", payerId);
        insertNeg.Parameters.AddWithValue("@valueDate", valueDate.ToDateTime(TimeOnly.MinValue));
        insertNeg.Parameters.AddWithValue("@expiresAt", expiresAt);
        insertNeg.Parameters.AddWithValue("@face", totalFace);
        insertNeg.Parameters.AddWithValue("@discount", totalDiscount);
        insertNeg.Parameters.AddWithValue("@commission", totalCommission);
        insertNeg.Parameters.AddWithValue("@net", totalNet);
        insertNeg.Parameters.AddWithValue("@now", now);
        await insertNeg.ExecuteNonQueryAsync(ct);

        foreach (var item in itemsToInsert)
        {
            var insertItem = new SqlCommand("""
                INSERT INTO dbo.negotiation_items
                    (negotiation_id, invoice_id, face_amount, days_to_maturity, discount_amount, commission_amount, net_amount)
                VALUES
                    (@negId, @invId, @face, @days, @discount, @commission, @net);
            """, conn, tx);
            insertItem.Parameters.AddWithValue("@negId", negId);
            insertItem.Parameters.AddWithValue("@invId", item.Id);
            insertItem.Parameters.AddWithValue("@face", item.Face);
            insertItem.Parameters.AddWithValue("@days", item.Days);
            insertItem.Parameters.AddWithValue("@discount", item.Discount);
            insertItem.Parameters.AddWithValue("@commission", item.Commission);
            insertItem.Parameters.AddWithValue("@net", item.Net);
            await insertItem.ExecuteNonQueryAsync(ct);
        }

        var audit = new SqlCommand("""
            INSERT INTO dbo.audit_events
                (entity_type, entity_id, from_state, to_state, actor_role, actor_id, correlation_id, created_at)
            VALUES
                ('NEGOTIATION', @idStr, 'NONE', 'QUOTED', 'SUPPLIER', @supplierId, @corr, @now);
        """, conn, tx);
        audit.Parameters.AddWithValue("@idStr", negId.ToString());
        audit.Parameters.AddWithValue("@supplierId", supplierId);
        audit.Parameters.AddWithValue("@corr", correlationId);
        audit.Parameters.AddWithValue("@now", now);
        await audit.ExecuteNonQueryAsync(ct);

        await tx.CommitAsync(ct);

        return new QuoteResult(negId, "QUOTED", payerId, valueDate, expiresAt, totalFace, totalDiscount, totalCommission, totalNet);
    }
}