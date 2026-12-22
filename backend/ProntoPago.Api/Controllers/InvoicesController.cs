using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace ProntoPago.Api.Controllers;

[ApiController]
[Route("api/invoices")]
[Authorize(Roles = "SUPPLIER")]
public sealed class InvoicesController : ControllerBase
{
    private readonly IConfiguration _configuration;

    public InvoicesController(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var supplierId = User.FindFirst("supplier_id")?.Value ?? User.FindFirst("sub")?.Value;
        var connStr = _configuration.GetConnectionString("DefaultConnection")!;

        await using var conn = new SqlConnection(connStr);
        await conn.OpenAsync(ct);

        var cmd = new SqlCommand("""
            SELECT id, payer_id, face_amount, due_date, status, active_negotiation_id
            FROM dbo.invoices
            WHERE supplier_id = @supplierId
            ORDER BY due_date ASC;
        """, conn);
        cmd.Parameters.AddWithValue("@supplierId", (object?)supplierId ?? DBNull.Value);

        var result = new List<object>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            result.Add(new
            {
                id = r.GetString(0),
                payerId = r.GetString(1),
                faceAmount = r.GetDecimal(2),
                dueDate = r.GetDateTime(3).ToString("yyyy-MM-dd"),
                status = r.GetString(4),
                activeNegotiationId = r.IsDBNull(5) ? (Guid?)null : r.GetGuid(5)
            });
        }

        return Ok(result);
    }
}