using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using ProntoPago.Domain;

namespace ProntoPago.Api.Controllers;

[ApiController]
[Route("api/operator/negotiations")]
[Authorize(Roles = "OPERATOR")]
public sealed class OperatorController : ControllerBase
{
    private readonly IConfiguration _configuration;
    private readonly IClock _clock;

    public OperatorController(IConfiguration configuration, IClock clock)
    {
        _configuration = configuration;
        _clock = clock;
    }

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? status, CancellationToken ct)
    {
        var connStr = _configuration.GetConnectionString("DefaultConnection")!;
        await using var conn = new SqlConnection(connStr);
        await conn.OpenAsync(ct);

        var cmd = new SqlCommand("""
            SELECT id, supplier_id, payer_id, status, total_face_amount, total_net_amount, payment_reference, updated_at
            FROM dbo.negotiations
            WHERE (@status IS NULL OR status = @status)
            ORDER BY updated_at DESC;
        """, conn);
        cmd.Parameters.AddWithValue("@status", (object?)status ?? DBNull.Value);

        var rows = new List<object>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            rows.Add(new
            {
                id = r.GetGuid(0),
                supplierId = r.GetString(1),
                payerId = r.GetString(2),
                status = r.GetString(3),
                totalFaceAmount = r.GetDecimal(4),
                totalNetAmount = r.GetDecimal(5),
                paymentReference = r.IsDBNull(6) ? null : r.GetString(6),
                updatedAt = r.GetDateTimeOffset(7)
            });
        }

        return Ok(rows);
    }

    [HttpPost("{id:guid}/retry")]
    public async Task<IActionResult> Retry(Guid id, CancellationToken ct)
    {
        var actorId = User.FindFirst("sub")?.Value ?? "operator";
        var correlationId = HttpContext.Items["CorrelationId"]?.ToString() ?? Guid.NewGuid().ToString("N");

        var connStr = _configuration.GetConnectionString("DefaultConnection")!;
        await using var conn = new SqlConnection(connStr);
        await conn.OpenAsync(ct);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        var upd = new SqlCommand("""
            UPDATE dbo.negotiations
            SET status = 'CONFIRMED', updated_at = @now
            WHERE id = @id AND status = 'DISBURSEMENT_FAILED';
        """, conn, tx);
        upd.Parameters.AddWithValue("@id", id);
        upd.Parameters.AddWithValue("@now", _clock.UtcNow);

        if (await upd.ExecuteNonQueryAsync(ct) == 0)
        {
            await tx.RollbackAsync(ct);
            return Conflict(new { code = "INVALID_STATE", message = "Solo se puede reintentar desde DISBURSEMENT_FAILED.", correlationId });
        }

        var audit = new SqlCommand("""
            INSERT INTO dbo.audit_events (entity_type, entity_id, from_state, to_state, actor_role, actor_id, correlation_id, created_at)
            VALUES ('NEGOTIATION', @idStr, 'DISBURSEMENT_FAILED', 'CONFIRMED', 'OPERATOR', @actor, @corr, @now);
        """, conn, tx);
        audit.Parameters.AddWithValue("@idStr", id.ToString());
        audit.Parameters.AddWithValue("@actor", actorId);
        audit.Parameters.AddWithValue("@corr", correlationId);
        audit.Parameters.AddWithValue("@now", _clock.UtcNow);
        await audit.ExecuteNonQueryAsync(ct);

        await tx.CommitAsync(ct);
        return Ok(new { id, status = "CONFIRMED", correlationId });
    }

    [HttpPost("{id:guid}/close")]
    public async Task<IActionResult> Close(Guid id, CancellationToken ct)
    {
        var actorId = User.FindFirst("sub")?.Value ?? "operator";
        var correlationId = HttpContext.Items["CorrelationId"]?.ToString() ?? Guid.NewGuid().ToString("N");

        var connStr = _configuration.GetConnectionString("DefaultConnection")!;
        await using var conn = new SqlConnection(connStr);
        await conn.OpenAsync(ct);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        var cmd = new SqlCommand("""
            DECLARE @payerId NVARCHAR(20), @face DECIMAL(18,2), @status NVARCHAR(30);
            SELECT @payerId = payer_id, @face = total_face_amount, @status = status
            FROM dbo.negotiations WITH (UPDLOCK, ROWLOCK)
            WHERE id = @id;

            IF @status IS NULL THROW 50001, 'NOT_FOUND', 1;
            IF @status NOT IN ('DISBURSEMENT_FAILED', 'CONFIRMED') THROW 50002, 'INVALID_STATE', 1;

            UPDATE dbo.payers WITH (UPDLOCK, ROWLOCK)
            SET reserved_amount = reserved_amount - @face
            WHERE id = @payerId;

            UPDATE i
            SET i.active_negotiation_id = NULL
            FROM dbo.invoices i
            INNER JOIN dbo.negotiation_items ni ON ni.invoice_id = i.id
            WHERE ni.negotiation_id = @id;

            UPDATE dbo.negotiations
            SET status = 'CLOSED', updated_at = @now
            WHERE id = @id;

            INSERT INTO dbo.audit_events (entity_type, entity_id, from_state, to_state, credit_delta_reserved, actor_role, actor_id, correlation_id, created_at)
            VALUES ('NEGOTIATION', @idStr, @status, 'CLOSED', -@face, 'OPERATOR', @actor, @corr, @now);
        """, conn, tx);
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@idStr", id.ToString());
        cmd.Parameters.AddWithValue("@actor", actorId);
        cmd.Parameters.AddWithValue("@corr", correlationId);
        cmd.Parameters.AddWithValue("@now", _clock.UtcNow);

        try
        {
            await cmd.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);
            return Ok(new { id, status = "CLOSED", correlationId });
        }
        catch (SqlException ex) when (ex.Number == 50001)
        {
            await tx.RollbackAsync(ct);
            return NotFound(new { code = "NOT_FOUND", message = "Negociación no encontrada.", correlationId });
        }
        catch (SqlException ex) when (ex.Number == 50002)
        {
            await tx.RollbackAsync(ct);
            return Conflict(new { code = "INVALID_STATE", message = "Estado no elegible para cierre.", correlationId });
        }
    }
}