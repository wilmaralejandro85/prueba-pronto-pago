namespace ProntoPago.Domain;

public sealed class ConfigurableClock : IClock
{
    private readonly ClockOptions _options;
    private readonly TimeZoneInfo _timeZone;

    public ConfigurableClock(ClockOptions options)
    {
        _options = options;
        _timeZone = TimeZoneInfo.FindSystemTimeZoneById(options.TimeZone);
    }

    public DateTimeOffset UtcNow =>
        DateTimeOffset.TryParse(_options.FixedNow, out var fixedNow)
            ? fixedNow.ToUniversalTime()
            : DateTimeOffset.UtcNow;

    public DateOnly Today =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(UtcNow, _timeZone).DateTime);
}