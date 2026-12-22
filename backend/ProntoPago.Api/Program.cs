using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using ProntoPago.Api.Auth;
using ProntoPago.Api.Middleware;
using ProntoPago.Domain;
using ProntoPago.Domain.Treasury;
using ProntoPago.Infrastructure.Persistence;
using ProntoPago.Infrastructure.Treasury;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Falta ConnectionStrings:DefaultConnection.");

// Reloj configurable
var clockOptions = builder.Configuration.GetSection("Clock").Get<ClockOptions>() ?? new ClockOptions();
builder.Services.AddSingleton(clockOptions);
builder.Services.AddSingleton<IClock, ConfigurableClock>();

// Tesorería simulada y worker asíncrono (Paso 5 / 6)
var treasuryOptions = builder.Configuration.GetSection("Treasury").Get<TreasuryOptions>() ?? new TreasuryOptions();
builder.Services.AddSingleton(treasuryOptions);
builder.Services.AddSingleton<ITreasuryGateway>(_ =>
    new SimulatedTreasuryGateway(connectionString, treasuryOptions));
builder.Services.AddHostedService(sp =>
    new DisbursementWorker(
        connectionString,
        sp.GetRequiredService<ITreasuryGateway>(),
        treasuryOptions,
        sp.GetRequiredService<IClock>(),
        sp.GetRequiredService<ILogger<DisbursementWorker>>()));

// Servicios de auth y negocio
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddScoped(sp =>
    new ConfirmNegotiationService(connectionString, sp.GetRequiredService<IClock>()));
builder.Services.AddScoped(sp =>
    new QuoteNegotiationService(connectionString, sp.GetRequiredService<IClock>()));
// JWT
var jwtSecret = builder.Configuration["Jwt:Secret"]
    ?? throw new InvalidOperationException("Falta Jwt:Secret.");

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
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret))
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddCors(options =>
{
    options.AddPolicy("AngularDev", policy =>
    {
        policy.WithOrigins("http://localhost:4200")
              .AllowAnyMethod()
              .AllowAnyHeader()
              .WithExposedHeaders("X-Correlation-Id");
    });
});

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();
app.UseCors("AngularDev");
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<CorrelationAndIdempotencyMiddleware>();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
app.MapControllers();

app.Run();