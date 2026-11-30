using EventFlow.Application.Payments;
using EventFlow.Domain.Payments;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Payments;

/// <summary>
/// Asks providers about payments still Pending or unclear, least recently checked first, so a lost
/// callback or a payer who never came back cannot leave a paid booking unconfirmed. Payments are
/// checked from a minute after they start until a day later; after that a person reconciles them.
/// </summary>
public sealed class PaymentReconciliation : IPaymentReconciliation
{
    public static readonly TimeSpan MinAge = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(1);

    private static readonly PaymentStatus[] Unsettled = [PaymentStatus.Pending, PaymentStatus.VerificationFailed];

    private readonly AppDbContext _db;
    private readonly IPaymentProviderRegistry _providers;
    private readonly IPaymentProcessor _processor;
    private readonly IRefundService _refunds;
    private readonly TimeProvider _clock;
    private readonly ILogger<PaymentReconciliation> _logger;

    public PaymentReconciliation(
        AppDbContext db, IPaymentProviderRegistry providers, IPaymentProcessor processor, IRefundService refunds, TimeProvider clock,
        ILogger<PaymentReconciliation> logger)
    {
        _db = db;
        _providers = providers;
        _processor = processor;
        _refunds = refunds;
        _clock = clock;
        _logger = logger;
    }

    public async Task<int> RecheckOpenPaymentsAsync(int batchSize, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        var now = _clock.GetUtcNow();
        var newest = now - MinAge;
        var oldest = now - MaxAge;
        // Only providers that are on can be asked; payments with others wait for a person (or for the provider to return).
        var enabled = _providers.Enabled.Select(p => p.Code).ToList();
        var due = await _db.Payments.AsNoTracking()
            .Where(p => Unsettled.Contains(p.Status) && p.CreatedAtUtc <= newest && p.CreatedAtUtc >= oldest && enabled.Contains(p.Provider))
            .OrderBy(p => p.LastCheckedAtUtc ?? DateTimeOffset.MinValue).ThenBy(p => p.CreatedAtUtc)
            .Select(p => new { p.Id, p.Provider, p.MerchantReference, p.ProviderTransactionId, p.Amount, p.CurrencyCode, Attempts = p.Attempts.Count })
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        foreach (var p in due)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var adapter = _providers.Get(p.Provider);
                var outcome = await adapter.VerifyAsync(
                    new VerifyPaymentRequest(p.MerchantReference, p.ProviderTransactionId, p.Amount, p.CurrencyCode, p.Attempts), cancellationToken);
                var update = await _processor.ApplyAsync(p.Id, outcome, cancellationToken);
                if (update.Changed)
                {
                    _logger.LogInformation("Re-check settled payment {Reference}: {From} -> {To}", p.MerchantReference, update.From, update.To);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One provider being down must not stop the others; this one is tried again later.
                _logger.LogWarning(ex, "Re-checking payment {Reference} with {Provider} failed", p.MerchantReference, p.Provider);
            }
            finally
            {
                await MarkCheckedAsync(p.Id, now, cancellationToken);
            }
        }
        // Refunds that could not reach their provider, or are still being processed there, move on too.
        await _refunds.ProgressInFlightAsync(batchSize, cancellationToken);
        return due.Count;
    }

    private async Task MarkCheckedAsync(Guid paymentId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        try
        {
            _db.ChangeTracker.Clear();
            var payment = await _db.Payments.SingleAsync(x => x.Id == paymentId, cancellationToken);
            payment.MarkChecked(now);
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Changed meanwhile by a callback: it was just checked anyway.
        }
        finally
        {
            _db.ChangeTracker.Clear();
        }
    }
}
