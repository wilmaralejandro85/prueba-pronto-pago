using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;

namespace ProntoPago.Api.Middleware;

public sealed class CorrelationAndIdempotencyMiddleware
{
    private readonly RequestDelegate _next;
    private readonly string _connectionString;

    public CorrelationAndIdempotencyMiddleware(RequestDelegate next, IConfiguration configuration)
    {
        _next = next;
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Falta DefaultConnection.");
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = context.Request.Headers["X-Correlation-Id"].FirstOrDefault()
                            ?? Guid.NewGuid().ToString("N");
        context.Items["CorrelationId"] = correlationId;
        context.Response.Headers["X-Correlation-Id"] = correlationId;

        var method = context.Request.Method;
        var path = context.Request.Path.Value ?? string.Empty;

        var isWrite = method is "POST" or "PUT" or "PATCH" or "DELETE";
        var isExcluded = path.StartsWith("/health", StringComparison.OrdinalIgnoreCase)
                         || path.StartsWith("/api/auth/", StringComparison.OrdinalIgnoreCase)
                         || path.StartsWith("/swagger", StringComparison.OrdinalIgnoreCase);

        if (!isWrite || isExcluded)
        {
            await _next(context);
            return;
        }

        var idempotencyKey = context.Request.Headers["Idempotency-Key"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(new
            {
                code = "MISSING_IDEMPOTENCY_KEY",
                message = "La cabecera Idempotency-Key es obligatoria para operaciones de escritura.",
                correlationId
            });
            return;
        }

        context.Request.EnableBuffering();
        using var reader = new StreamReader(context.Request.Body, Encoding.UTF8, leaveOpen: true);
        var body = await reader.ReadToEndAsync();
        context.Request.Body.Position = 0;

        var requestHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{method}:{path}:{body}")));
        var actorId = context.User.FindFirst("sub")?.Value ?? "anonymous";

        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();

        try
        {
            var insertCmd = new SqlCommand("""
                INSERT INTO dbo.idempotency_keys (idempotency_key, endpoint, actor_id, request_hash, status, expires_at)
                VALUES (@key, @endpoint, @actorId, @hash, 'IN_PROGRESS', DATEADD(HOUR, 24, SYSDATETIMEOFFSET()));
            """, conn);
            insertCmd.Parameters.AddWithValue("@key", idempotencyKey);
            insertCmd.Parameters.AddWithValue("@endpoint", path);
            insertCmd.Parameters.AddWithValue("@actorId", actorId);
            insertCmd.Parameters.AddWithValue("@hash", requestHash);
            await insertCmd.ExecuteNonQueryAsync();
        }
        catch (SqlException ex) when (ex.Number is 2627 or 2601)
        {
            var selectCmd = new SqlCommand("""
                SELECT request_hash, status, response_code, response_body
                FROM dbo.idempotency_keys
                WHERE idempotency_key = @key AND endpoint = @endpoint AND actor_id = @actorId;
            """, conn);
            selectCmd.Parameters.AddWithValue("@key", idempotencyKey);
            selectCmd.Parameters.AddWithValue("@endpoint", path);
            selectCmd.Parameters.AddWithValue("@actorId", actorId);

            await using var sqlReader = await selectCmd.ExecuteReaderAsync();
            if (await sqlReader.ReadAsync())
            {
                var existingHash = sqlReader.GetString(0).Trim();
                var status = sqlReader.GetString(1);

                if (!string.Equals(existingHash, requestHash, StringComparison.OrdinalIgnoreCase))
                {
                    context.Response.StatusCode = StatusCodes.Status409Conflict;
                    await context.Response.WriteAsJsonAsync(new
                    {
                        code = "IDEMPOTENCY_KEY_REUSED_WITH_DIFFERENT_PAYLOAD",
                        message = "La clave de idempotencia ya fue usada con otro contenido.",
                        correlationId
                    });
                    return;
                }

                if (status == "IN_PROGRESS")
                {
                    context.Response.StatusCode = StatusCodes.Status409Conflict;
                    await context.Response.WriteAsJsonAsync(new
                    {
                        code = "IDEMPOTENCY_REQUEST_IN_PROGRESS",
                        message = "Ya existe una solicitud idéntica en proceso.",
                        correlationId
                    });
                    return;
                }

                context.Response.StatusCode = sqlReader.GetInt32(2);
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync(sqlReader.GetString(3));
                return;
            }
        }

        var originalBody = context.Response.Body;
        using var memStream = new MemoryStream();
        context.Response.Body = memStream;

        try
        {
            await _next(context);

            memStream.Position = 0;
            var responseBody = await new StreamReader(memStream).ReadToEndAsync();
            memStream.Position = 0;
            await memStream.CopyToAsync(originalBody);

            var updateCmd = new SqlCommand("""
                UPDATE dbo.idempotency_keys
                SET status = 'COMPLETED', response_code = @code, response_body = @body
                WHERE idempotency_key = @key AND endpoint = @endpoint AND actor_id = @actorId;
            """, conn);
            updateCmd.Parameters.AddWithValue("@code", context.Response.StatusCode);
            updateCmd.Parameters.AddWithValue("@body", responseBody);
            updateCmd.Parameters.AddWithValue("@key", idempotencyKey);
            updateCmd.Parameters.AddWithValue("@endpoint", path);
            updateCmd.Parameters.AddWithValue("@actorId", actorId);
            await updateCmd.ExecuteNonQueryAsync();
        }
        finally
        {
            context.Response.Body = originalBody;
        }
    }
}