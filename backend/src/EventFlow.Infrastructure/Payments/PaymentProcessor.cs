using EventFlow.Application.Inventory;
using EventFlow.Application.Payments;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;
using EventFlow.Domain.Payments;
using EventFlow.Infrastructure.Inventory;
using EventFlow.Infrastructure.Notifications;
using EventFlow.Infrastructure.Persistence;
using EventFlow.Infrastructure.Ticketing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Payments;

/// <summary>
/// The payment, its booking and the booking's places change together in one transaction, or not at
/// all. Both carry a version check, so if anything changed meanwhile (another callback, the expiry
/// job) the work is redone on fresh state. The same outcome twice changes nothing (FR-PAY-08).
/// </summary>
public sealed class PaymentProcessor : IPaymentProcessor
{
    private const int Attempts = 3;

    private static readonly string[] NoRoomCodes = [ErrorCodes.TicketSoldOut, ErrorCodes.SlotSoldOut, ErrorCodes.EventCapacityExceeded];

    private readonly AppDbContext _db;
    private readonly IInventoryReservationService _inventory;
    private readonly IInventoryCounterStore _transactions;
    private readonly IRefundService _refunds;
    private readonly TicketIssuer _tickets;
    private readonly BookingNotifications _notifications;
    private readonly TimeProvider _clock;
    private readonly ILogger<PaymentProcessor> _logger;

    public PaymentProcessor(
        AppDbContext db, IInventoryReservationService inventory, IInventoryCounterStore transactions, IRefundService refunds,
        TimeProvider clock, TicketIssuer tickets, BookingNotifications notifications, ILogger<PaymentProcessor> logger)
    {
        _notifications = notifications;
        _tickets = tickets;
        _db = db;
        _inventory = inventory;
        _transactions = transactions;
        _refunds = refunds;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>Internal signal: a late payment cannot be honoured, so the work is redone as a refund.</summary>
    private sealed class CannotHonour(string reason) : Exception(reason);

    public async Task<PaymentUpdate> ApplyAsync(Guid paymentId, PaymentOutcome outcome, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await _transactions.InTransactionAsync(ct => ApplyOnceAsync(paymentId, outcome, ct), cancellationToken);
            }
            catch (DbUpdateConcurrencyException) when (attempt < Attempts)
            {
                _logger.LogInformation("Payment {PaymentId} or its booking changed while applying an outcome; retrying", paymentId);
            }
            catch (CannotHonour late)
            {
                _db.ChangeTracker.Clear();
                return await RefundLateAsync(paymentId, outcome, late.Message, cancellationToken);
            }
            finally
            {
                _db.ChangeTracker.Clear();
            }
        }
    }

    /// <summary>
    /// The late-payment policy's other branch (FR-PAY-11): the money is recorded, the booking is held for
    /// review, and a full refund is recorded, all together; then the refund is sent to the provider. The
    /// places are never oversold to honour it.
    /// </summary>
    private async Task<PaymentUpdate> RefundLateAsync(Guid paymentId, PaymentOutcome outcome, string reason, CancellationToken cancellationToken)
    {
        Guid? refundId = null;
        PaymentUpdate update = null!;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await _transactions.InTransactionAsync(async ct =>
                {
                    _db.ChangeTracker.Clear();
                    var payment = await _db.Payments.SingleAsync(p => p.Id == paymentId, ct);
                    var booking = await _db.Bookings.SingleAsync(b => b.Id == payment.BookingId, ct);
                    var now = _clock.GetUtcNow();
                    update = payment.ApplyOutcome(outcome, now);
                    if (payment.Status != PaymentStatus.Succeeded)
                    {
                        return false; // handled meanwhile, or not money after all
                    }
                    if (booking.Status == BookingStatus.Expired)
                    {
                        booking.MarkForPaymentReview(now, $"Paid after the hold ended, but {reason} Refunding in full.");
                    }
                    var refund = payment.RequestRefund(payment.Amount, $"Late payment that could not be honoured: {reason}", BookingActor.System, now);
                    _db.Refunds.Add(refund);
                    await _notifications.LatePaymentRefundingAsync(booking, refund, reason, ct);
                    await _db.SaveChangesAsync(ct);
                    refundId = refund.Id;
                    return true;
                }, cancellationToken);
                break;
            }
            catch (DbUpdateConcurrencyException) when (attempt < Attempts)
            {
                _logger.LogInformation("Payment {PaymentId} changed while recording a late refund; retrying", paymentId);
            }
            finally
            {
                _db.ChangeTracker.Clear();
            }
        }

        if (refundId is { } id)
        {
            _logger.LogWarning("Late payment {PaymentId} cannot be honoured ({Reason}); refunding in full", paymentId, reason);
            await _refunds.SendAsync(id, cancellationToken); // never throws for provider trouble; retried later if needed
        }
        return update;
    }

    private async Task<PaymentUpdate> ApplyOnceAsync(Guid paymentId, PaymentOutcome outcome, CancellationToken ct)
    {
        _db.ChangeTracker.Clear(); // each try starts from the database's current state
        var payment = await _db.Payments.SingleAsync(p => p.Id == paymentId, ct);
        var booking = await _db.Bookings.Include(b => b.Items).SingleAsync(b => b.Id == payment.BookingId, ct);
        var now = _clock.GetUtcNow();

        var update = payment.ApplyOutcome(outcome, now);
        if (update.ConflictingTransaction)
        {
            _logger.LogWarning(
                "Payment {Reference} already paid by {Existing}; provider reports another transaction {Other}: needs reconciliation",
                payment.MerchantReference, payment.ProviderTransactionId, outcome.ProviderTransactionId);
        }
        if (!update.Changed)
        {
            return update; // duplicate news: nothing to save
        }

        var lines = booking.Items.Select(i => new CapacityLine(i.TicketTypeId, i.EventSlotId, i.Quantity)).ToList();
        var release = InventoryEffect.None;
        switch (update.BookingAction)
        {
            case BookingAction.Confirm when booking.Status == BookingStatus.PendingPayment:
                release = booking.Confirm(now, BookingActor.System, reason: $"Payment {payment.MerchantReference} verified.").Effect;
                break;
            case BookingAction.Confirm when booking.Status == BookingStatus.Expired:
                // Late payment (FR-PAY-11): honour it only if the event is still ahead and the places are
                // still free (checked atomically below); otherwise refund it.
                var evt = await _db.Events.AsNoTracking().SingleAsync(e => e.Id == booking.EventId, ct);
                if (evt.Status != EventStatus.Published || evt.IsSuspended || now >= evt.StartsAtUtc)
                {
                    throw new CannotHonour("the event has started, ended, was cancelled or is suspended.");
                }
                // Take the places first: nothing about the booking changes unless they are secured.
                try
                {
                    await _inventory.ReserveAsync(booking.EventId, lines, booking.Id, booking.PublicBookingNumber, ct);
                }
                catch (DomainException full) when (NoRoomCodes.Contains(full.Code))
                {
                    throw new CannotHonour("the places were taken by someone else meanwhile.");
                }
                release = booking.Confirm(now, BookingActor.System,
                    reason: $"Payment {payment.MerchantReference} arrived after the hold ended; the places were still free.").Effect;
                break;
            case BookingAction.Confirm when booking.Status == BookingStatus.Cancelled:
                throw new CannotHonour("the booking had been cancelled.");
            case BookingAction.Confirm:
                _logger.LogWarning(
                    "Payment {Reference} succeeded for booking {BookingNumber} in status {Status}: needs a refund or a person",
                    payment.MerchantReference, booking.PublicBookingNumber, booking.Status);
                break;
            case BookingAction.Review when booking.Status is BookingStatus.PendingPayment or BookingStatus.Expired:
                booking.MarkForPaymentReview(now, payment.FailureMessage ?? "The payment needs checking.");
                break;
        }

        if (release is InventoryEffect.ConfirmReserved or InventoryEffect.ReserveAndConfirm)
        {
            // One ticket per attendee, and the emails about them, saved with the confirmation.
            var tickets = await _tickets.IssueAsync(booking, now, ct);
            await _notifications.BookingConfirmedAsync(booking, tickets, payment, ct);
        }
        else if (update.BookingAction == BookingAction.Review && booking.Status == BookingStatus.PaymentReview)
        {
            await _notifications.PaymentUnderReviewAsync(booking, payment, ct);
        }
        else if (update.Changed && update.To == PaymentStatus.Failed)
        {
            await _notifications.PaymentFailedAsync(booking, payment, ct);
        }

        await _db.SaveChangesAsync(ct); // version checks on payment and booking

        // Held places (reserved at booking, or just above for a late payment) become confirmed.
        if (release is InventoryEffect.ConfirmReserved or InventoryEffect.ReserveAndConfirm)
        {
            await _inventory.ConfirmAsync(booking.EventId, lines, booking.Id, booking.PublicBookingNumber, ct);
        }

        _logger.LogInformation(
            "Payment {Reference} {From} -> {To}; booking {BookingNumber} is {BookingStatus}",
            payment.MerchantReference, update.From, update.To, booking.PublicBookingNumber, booking.Status);
        return update;
    }
}
