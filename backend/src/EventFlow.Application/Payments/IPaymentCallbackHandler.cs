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
}

/// <summary>Re-checks payments whose outcome is still open with their providers (a lost callback must not strand a paid booking).</summary>
public interface IPaymentReconciliation
{
    /// <summary>Verifies up to <paramref name="batchSize"/> open payments; returns how many it checked.</summary>
    Task<int> RecheckOpenPaymentsAsync(int batchSize, CancellationToken cancellationToken);
}
