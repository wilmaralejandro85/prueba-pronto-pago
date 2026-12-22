namespace ProntoPago.Domain;

public sealed class ClockOptions
{
    public string? FixedNow { get; init; }
    public string TimeZone { get; init; } = "America/Bogota";
}
