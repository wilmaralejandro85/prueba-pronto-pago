using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using ProntoPago.Api.Auth;
using ProntoPago.Api.Middleware;
using ProntoPago.Domain;
using ProntoPago.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Reloj configurable
var clockOptions = builder.Configuration.GetSection("Clock").Get<ClockOptions>() ?? new ClockOptions();
builder.Services.AddSingleton(clockOptions);
builder.Services.AddSingleton<IClock, ConfigurableClock>();

// Servicios de auth y negocio
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddScoped(sp =>
{
    var connStr = builder.Configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("Falta ConnectionStrings:DefaultConnection.");
    return new ConfirmNegotiationService(connStr, sp.GetRequiredService<IClock>());
});

// JWT
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
		options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"] ?? "pronto-pago-demo",
            ValidAudience = builder.Configuration["Jwt:Audience"] ?? "pronto-pago-clients",
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Secret"]!))
        };
    });

builder.Services.AddAuthorization();

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();

app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<CorrelationAndIdempotencyMiddleware>();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
app.MapControllers();

app.Run();