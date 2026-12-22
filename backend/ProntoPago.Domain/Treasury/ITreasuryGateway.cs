namespace ProntoPago.Domain.Treasury;

public enum TreasuryOutcome
{
    Paid,
    TransientFailure,
    AmbiguousTimeout,
    PermanentRejection
}

public sealed record TreasuryPaymentResult(
    TreasuryOutcome Outcome,
    string PaymentReference,
    string Message
);

public interface ITreasuryGateway
{
    Task<TreasuryPaymentResult> DisburseAsync(
        Guid negotiationId,
        string paymentReference,
        decimal amount,
        int attemptNumber,
        CancellationToken ct = default);

    Task<TreasuryOutcome> QueryStatusAsync(
        string paymentReference,
        CancellationToken ct = default);
}