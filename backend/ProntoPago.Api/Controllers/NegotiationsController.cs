using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProntoPago.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;

namespace ProntoPago.Api.Controllers;

[ApiController]
[Route("api/negotiations")]
[Authorize(Roles = "SUPPLIER")]
public sealed class NegotiationsController : ControllerBase
{
    private readonly ConfirmNegotiationService _confirmService;

    public NegotiationsController(ConfirmNegotiationService confirmService)
    {
        _confirmService = confirmService;
    }

    [HttpPost("{id:guid}/confirm")]
    public async Task<IActionResult> Confirm(Guid id, CancellationToken ct)
    {
        var supplierId = User.FindFirst("supplier_id")?.Value;
        if (string.IsNullOrWhiteSpace(supplierId))
        {
            return Forbid();
        }

        var actorId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                        ?? User.FindFirst("sub")?.Value
                        ?? "unknown";

        var correlationId = HttpContext.Items["CorrelationId"]?.ToString()
                              ?? Request.Headers["X-Correlation-Id"].FirstOrDefault()
                              ?? Guid.NewGuid().ToString("N");

        var result = await _confirmService.ConfirmAsync(id, supplierId, actorId, correlationId, ct);

        return StatusCode(result.StatusCode, new
        {
            code = result.Code,
            message = result.Message,
            correlationId,
            data = result.Data
        });
    }
	
	public sealed record CreateQuoteRequest(List<string> InvoiceIds);

    [HttpPost("quotes")]
    [Authorize(Roles = "SUPPLIER")]
    public async Task<IActionResult> CreateQuote(
        [FromBody] CreateQuoteRequest request,
        [FromServices] QuoteNegotiationService quoteService,
        CancellationToken ct)
    {
        var supplierId = User.FindFirst("supplier_id")?.Value ?? User.FindFirst("sub")?.Value ?? "S-001";
        var correlationId = HttpContext.Items["CorrelationId"]?.ToString() ?? Guid.NewGuid().ToString("N");

        try
        {
            var quote = await quoteService.CreateQuoteAsync(supplierId, request.InvoiceIds, correlationId, ct);
            return Created($"/api/negotiations/{quote.NegotiationId}", quote);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { code = "QUOTE_ERROR", message = ex.Message, correlationId });
        }
    }

    [HttpGet]
    [Authorize(Roles = "SUPPLIER")]
    public async Task<IActionResult> ListMine([FromServices] IConfiguration configuration, CancellationToken ct)
    {
        var supplierId = User.FindFirst("supplier_id")?.Value ?? User.FindFirst("sub")?.Value;
        var connStr = configuration.GetConnectionString("DefaultConnection")!;

        await using var conn = new SqlConnection(connStr);
        await conn.OpenAsync(ct);

        var cmd = new SqlCommand("""
            SELECT id, payer_id, status, total_face_amount, total_discount, total_commission, total_net_amount, payment_reference, updated_at
            FROM dbo.negotiations
            WHERE supplier_id = @supplierId
            ORDER BY updated_at DESC;
        """, conn);
        cmd.Parameters.AddWithValue("@supplierId", (object?)supplierId ?? DBNull.Value);

        var list = new List<object>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new
            {
                id = r.GetGuid(0),
                payerId = r.GetString(1),
                status = r.GetString(2),
                totalFaceAmount = r.GetDecimal(3),
                totalDiscount = r.GetDecimal(4),
                totalCommission = r.GetDecimal(5),
                totalNetAmount = r.GetDecimal(6),
                paymentReference = r.IsDBNull(7) ? null : r.GetString(7),
                updatedAt = r.GetDateTimeOffset(8)
            });
        }

        return Ok(list);
    }
}

