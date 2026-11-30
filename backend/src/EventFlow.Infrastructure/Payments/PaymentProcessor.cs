using EventFlow.Application.Inventory;
using EventFlow.Application.Payments;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Inventory;
using EventFlow.Domain.Payments;
using EventFlow.Infrastructure.Inventory;
using EventFlow.Infrastructure.Persistence;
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

    private readonly AppDbContext _db;
    private readonly IInventoryReservationService _inventory;
    private readonly IInventoryCounterStore _transactions;
    private readonly TimeProvider _clock;
    private readonly ILogger<PaymentProcessor> _logger;

    public PaymentProcessor(
        AppDbContext db, IInventoryReservationService inventory, IInventoryCounterStore transactions, TimeProvider clock,
        ILogger<PaymentProcessor> logger)
    {
        _db = db;
        _inventory = inventory;
        _transactions = transactions;
        _clock = clock;
        _logger = logger;
    }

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
            finally
            {
                _db.ChangeTracker.Clear();
            }
        }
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

        var release = InventoryEffect.None;
        switch (update.BookingAction)
        {
            case BookingAction.Confirm when booking.Status == BookingStatus.PendingPayment:
                release = booking.Confirm(now, BookingActor.System, reason: $"Payment {payment.MerchantReference} verified.").Effect;
                break;
            case BookingAction.Confirm when booking.Status == BookingStatus.Expired:
                // Paid after the hold ended and the places were released. Phase 6.4 adds the policy (take
                // the places again if still free, otherwise refund); until then a person decides.
                booking.MarkForPaymentReview(now, $"Payment {payment.MerchantReference} arrived after the hold ended.");
                break;
            case BookingAction.Confirm:
                _logger.LogWarning(
                    "Payment {Reference} succeeded for booking {BookingNumber} in status {Status}: needs a refund or a person",
                    payment.MerchantReference, booking.PublicBookingNumber, booking.Status);
                break;
            case BookingAction.Review when booking.Status is BookingStatus.PendingPayment or BookingStatus.Expired:
                booking.MarkForPaymentReview(now, payment.FailureMessage ?? "The payment needs checking.");
                break;
        }

        await _db.SaveChangesAsync(ct); // version checks on payment and booking

        if (release == InventoryEffect.ConfirmReserved)
        {
            var lines = booking.Items.Select(i => new CapacityLine(i.TicketTypeId, i.EventSlotId, i.Quantity)).ToList();
            await _inventory.ConfirmAsync(booking.EventId, lines, booking.Id, booking.PublicBookingNumber, ct);
        }

        _logger.LogInformation(
            "Payment {Reference} {From} -> {To}; booking {BookingNumber} is {BookingStatus}",
            payment.MerchantReference, update.From, update.To, booking.PublicBookingNumber, booking.Status);
        return update;
    }
}
