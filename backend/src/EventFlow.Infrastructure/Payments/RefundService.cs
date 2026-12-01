using EventFlow.Application.Payments;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Payments;
using EventFlow.Infrastructure.Notifications;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Payments;

/// <summary>
/// The provider is called outside any database transaction; its answer is then saved with version
/// checks. A refund that could not reach the provider stays Pending and is sent again later.
/// </summary>
public sealed class RefundService : IRefundService
{
    /// <summary>Refunds younger than this are left to the request that created them.</summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(1);

    private static readonly RefundStatus[] InFlight = [RefundStatus.Pending, RefundStatus.Processing];

    private readonly AppDbContext _db;
    private readonly IPaymentProviderRegistry _providers;
    private readonly TimeProvider _clock;
    private readonly BookingNotifications _notifications;
    private readonly ILogger<RefundService> _logger;

    public RefundService(
        AppDbContext db, IPaymentProviderRegistry providers, TimeProvider clock, BookingNotifications notifications, ILogger<RefundService> logger)
    {
        _notifications = notifications;
        _db = db;
        _providers = providers;
        _clock = clock;
        _logger = logger;
    }

    public async Task<RefundStatus> SendAsync(Guid refundId, CancellationToken cancellationToken)
    {
        _db.ChangeTracker.Clear();
        var refund = await _db.Refunds.AsNoTracking().SingleAsync(r => r.Id == refundId, cancellationToken);
        if (!RefundStatusRules.InFlight(refund.Status))
        {
            return refund.Status;
        }
        var payment = await _db.Payments.AsNoTracking().Include(p => p.Attempts).SingleAsync(p => p.Id == refund.PaymentId, cancellationToken);

        RefundOutcome outcome;
        try
        {
            var provider = _providers.Get(payment.Provider);
            outcome = refund.Status == RefundStatus.Pending
                ? await provider.RefundAsync(new RefundPaymentRequest(
                    refund.Id, payment.MerchantReference, payment.ProviderTransactionId, refund.Amount, refund.CurrencyCode, refund.Reason,
                    payment.Amount, payment.Attempts.Count), cancellationToken)
                : await provider.QueryRefundAsync(new RefundLookup(refund.Id, refund.ProviderRefundReference), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Refund {RefundId} of payment {Reference} could not reach {Provider}; trying again later",
                refund.Id, payment.MerchantReference, payment.Provider);
            return refund.Status;
        }

        try
        {
            return await ApplyAsync(refund.Id, outcome, cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Applied meanwhile by another run; the next look sees the result.
            _db.ChangeTracker.Clear();
            return (await _db.Refunds.AsNoTracking().SingleAsync(r => r.Id == refundId, cancellationToken)).Status;
        }
    }

    public async Task<int> ProgressInFlightAsync(int batchSize, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        var before = _clock.GetUtcNow() - RetryAfter;
        var ids = await _db.Refunds.AsNoTracking()
            .Where(r => InFlight.Contains(r.Status) && r.RequestedAtUtc <= before)
            .OrderBy(r => r.RequestedAtUtc)
            .Select(r => r.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken);
        foreach (var id in ids)
        {
            await SendAsync(id, cancellationToken);
        }
        return ids.Count;
    }

    private async Task<RefundStatus> ApplyAsync(Guid refundId, RefundOutcome outcome, CancellationToken cancellationToken)
    {
        _db.ChangeTracker.Clear();
        var refund = await _db.Refunds.SingleAsync(r => r.Id == refundId, cancellationToken);
        if (!RefundStatusRules.InFlight(refund.Status))
        {
            return refund.Status;
        }
        var payment = await _db.Payments.SingleAsync(p => p.Id == refund.PaymentId, cancellationToken);
        var now = _clock.GetUtcNow();

        switch (outcome.Status)
        {
            case ProviderRefundStatus.Succeeded:
                payment.CompleteRefund(refund, succeeded: true, outcome.ProviderRefundReference, null, now);
                await CloseLateBookingAsync(payment, refund, now, cancellationToken);
                await _notifications.RefundCompletedAsync(refund, cancellationToken);
                _logger.LogInformation("Refund {RefundId}: {Amount} {Currency} returned for payment {Reference}",
                    refund.Id, refund.Amount, refund.CurrencyCode, payment.MerchantReference);
                break;
            case ProviderRefundStatus.Failed:
                payment.CompleteRefund(refund, succeeded: false, outcome.ProviderRefundReference, outcome.FailureMessage, now);
                _logger.LogError("Refund {RefundId} for payment {Reference} failed at the provider: {Message}. A person must follow up.",
                    refund.Id, payment.MerchantReference, outcome.FailureMessage);
                break;
            default:
                if (refund.Status == RefundStatus.Pending)
                {
                    refund.MarkProcessing(outcome.ProviderRefundReference);
                }
                break;
        }
        await _db.SaveChangesAsync(cancellationToken);
        return refund.Status;
    }

    /// <summary>A booking held for review only because its late payment could not be honoured ends once that money is back.</summary>
    private async Task CloseLateBookingAsync(Payment payment, Refund refund, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (payment.Status != PaymentStatus.Refunded)
        {
            return;
        }
        var booking = await _db.Bookings.SingleAsync(b => b.Id == payment.BookingId, cancellationToken);
        if (booking.Status == BookingStatus.PaymentReview)
        {
            booking.Cancel(now, BookingActor.System, reason: $"{refund.Reason} The payment was refunded in full.");
        }
    }
}
