using EventFlow.Domain.Payments;

namespace EventFlow.Application.Payments;

/// <summary>What became of a callback, and the HTTP answer the provider should get.</summary>
public sealed record CallbackHandling(CallbackProcessingStatus Status, string Message);

/// <summary>
/// Provider callbacks and webhooks (FR-PAY-06..08, PRD §10.2 "verify payment callbacks and protect
/// against replay"). Each is logged by hash, checked for authenticity by its provider's adapter, and
/// never trusted on its own: the outcome always comes from asking the provider directly, then goes
/// through <see cref="IPaymentProcessor"/>, so a repeated callback has no further effect.
/// </summary>
public interface IPaymentCallbackHandler
{
    Task<CallbackHandling> HandleAsync(string provider, ProviderCallback callback, CancellationToken cancellationToken);

    /// <summary>
    /// The payer's browser coming back from a provider to the platform's return endpoint, as eSewa
    /// does. Whatever it carries is handled like a callback (authenticated, then verified with the
    /// provider); the payer is then sent on to the booking page, which shows the verified state.
    /// Returns that page (the bookings list if the payment is unknown); never throws for bad input.
    /// </summary>
    Task<Uri> HandleReturnAsync(
        string provider, string merchantReference, bool cancelled, ProviderCallback callback, CancellationToken cancellationToken);
}

/// <summary>Re-checks payments whose outcome is still open with their providers (a lost callback must not strand a paid booking).</summary>
public interface IPaymentReconciliation
{
    /// <summary>Verifies up to <paramref name="batchSize"/> open payments; returns how many it checked.</summary>
    Task<int> RecheckOpenPaymentsAsync(int batchSize, CancellationToken cancellationToken);
}
