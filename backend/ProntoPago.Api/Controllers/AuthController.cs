using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using ProntoPago.Api.Auth;

namespace ProntoPago.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController : ControllerBase
{
    private readonly IConfiguration _configuration;
    private readonly JwtTokenService _jwtTokenService;

    public AuthController(IConfiguration configuration, JwtTokenService jwtTokenService)
    {
        _configuration = configuration;
        _jwtTokenService = jwtTokenService;
    }

    public sealed record DemoLoginRequest(string Email);

    [AllowAnonymous]
    [HttpPost("demo-login")]
    public async Task<IActionResult> DemoLogin([FromBody] DemoLoginRequest request)
    {
        var connStr = _configuration.GetConnectionString("DefaultConnection")!;
        await using var conn = new SqlConnection(connStr);
        await conn.OpenAsync();

        var cmd = new SqlCommand("""
            SELECT id, supplier_id, email, role, name
            FROM dbo.users
            WHERE email = @email;
        """, conn);
        cmd.Parameters.AddWithValue("@email", request.Email.Trim().ToLowerInvariant());

        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return Unauthorized(new { code = "INVALID_USER", message = "Usuario no encontrado." });
        }

        var userId = reader.GetString(0);
        var supplierId = reader.IsDBNull(1) ? null : reader.GetString(1);
        var email = reader.GetString(2);
        var role = reader.GetString(3);
        var name = reader.GetString(4);

        var token = _jwtTokenService.GenerateToken(userId, email, role, supplierId);
        return Ok(new { token, user = new { userId, email, role, supplierId, name } });
    }
}