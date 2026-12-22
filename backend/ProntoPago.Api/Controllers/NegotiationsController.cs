using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProntoPago.Infrastructure.Persistence;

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
}