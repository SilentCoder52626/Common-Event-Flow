namespace EventFlow.Application.Payments;

/// <summary>What the payer does on the simulated gateway page.</summary>
public enum SimulatedChoice
{
    Pay,
    Fail,
    Cancel,
}

/// <summary>A simulated gateway session, as its "payment page" shows it.</summary>
public sealed record SimulatedSession(
    string MerchantReference,
    string BookingNumber,
    decimal Amount,
    string CurrencyCode,
    string Status,
    Uri ReturnUrl,
    Uri CancelUrl);

/// <summary>
/// The simulated provider's own "payment page" (FR-PAY-02). Test money only; never available in
/// production. Completing a session records the provider-side result; the platform still learns it
/// only by verifying with the provider, as with a real one.
/// </summary>
public interface ISimulatedGateway
{
    Task<SimulatedSession?> GetAsync(string merchantReference, CancellationToken cancellationToken);

    /// <summary>
    /// Records the payer's choice and returns where the gateway sends them back. <paramref name="paidAmount"/>
    /// lets tests simulate a provider reporting a different amount than was due.
    /// </summary>
    Task<Uri> CompleteAsync(string merchantReference, SimulatedChoice choice, decimal? paidAmount, CancellationToken cancellationToken);

    /// <summary>
    /// The signed callback the gateway sends after a payer's choice, as a real provider's webhook would
    /// arrive. Null while the session is still pending (nothing to report).
    /// </summary>
    Task<ProviderCallback?> CallbackForAsync(string merchantReference, CancellationToken cancellationToken);
}
