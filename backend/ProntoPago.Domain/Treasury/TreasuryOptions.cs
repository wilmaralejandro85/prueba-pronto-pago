namespace ProntoPago.Domain.Treasury;

public sealed class TreasuryOptions
{
    public string Mode { get; init; } = "OK"; // OK | TRANSIENT_ERROR | TIMEOUT_AFTER_SUCCESS | PERMANENT_REJECTION
    public int TransientFailuresBeforeSuccess { get; init; } = 2;
    public int RetryDelaySeconds { get; init; } = 2;
}