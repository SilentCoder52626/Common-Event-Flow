using EventFlow.Application.Bookings;
using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Inventory;
using EventFlow.Application.Payments;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Common;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;
using EventFlow.Domain.Payments;
using EventFlow.Infrastructure.Inventory;
using EventFlow.Infrastructure.Notifications;
using EventFlow.Infrastructure.Persistence;
using EventFlow.Infrastructure.Ticketing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Bookings;

public sealed class BookingCancellationService : IBookingCancellationService
{
    /// <summary>Payments with money that a cancellation may give back. Others (e.g. awaiting reconciliation) are left to a person.</summary>
    private static readonly PaymentStatus[] Paid = [PaymentStatus.Succeeded, PaymentStatus.PartiallyRefunded, PaymentStatus.RefundPending];

    private readonly AppDbContext _db;
    private readonly IBookingService _bookings;
    private readonly IInventoryReservationService _inventory;
    private readonly IInventoryCounterStore _transactions;
    private readonly IRefundService _refunds;
    private readonly TicketIssuer _tickets;
    private readonly BookingNotifications _notifications;
    private readonly IEventAccessGuard _access;
    private readonly IAuditTrail _audit;
    private readonly TimeProvider _clock;
    private readonly ILogger<BookingCancellationService> _logger;

    public BookingCancellationService(
        AppDbContext db, IBookingService bookings, IInventoryReservationService inventory, IInventoryCounterStore transactions,
        IRefundService refunds, IEventAccessGuard access, IAuditTrail audit, TimeProvider clock, TicketIssuer tickets,
        BookingNotifications notifications, ILogger<BookingCancellationService> logger)
    {
        _notifications = notifications;
        _tickets = tickets;
        _db = db;
        _bookings = bookings;
        _inventory = inventory;
        _transactions = transactions;
        _refunds = refunds;
        _access = access;
        _audit = audit;
        _clock = clock;
        _logger = logger;
    }

    public async Task<BookingDetailView> CancelMineAsync(Guid userId, Guid bookingId, string? reason, CancellationToken cancellationToken)
    {
        var (booking, _) = await CancelAsync(
            ct => _db.Bookings.Include(b => b.Items).Include(b => b.History).AsSplitQuery()
                .SingleOrDefaultAsync(b => b.Id == bookingId && b.UserId == userId, ct),
            BookingActor.Attendee, userId, reason, PolicyRefund, cancellationToken);

        _logger.LogInformation("Booking {BookingNumber} ({BookingId}) cancelled by its attendee", booking.PublicBookingNumber, booking.Id);
        return await _bookings.GetMineAsync(userId, bookingId, cancellationToken);
    }

    public async Task<OrganizerCancellationView> CancelForOrganizerAsync(
        Guid ownerUserId, Guid eventId, Guid bookingId, string reason, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(ownerUserId, eventId, EventOperation.ManageBookings, cancellationToken);
        var (booking, refundId) = await CancelAsync(
            ct => _db.Bookings.Include(b => b.Items).Include(b => b.History).AsSplitQuery()
                .SingleOrDefaultAsync(b => b.Id == bookingId && b.EventId == eventId, ct),
            BookingActor.Organizer, ownerUserId, reason, (_, payment) => payment.Refundable, cancellationToken);

        _logger.LogInformation("Booking {BookingNumber} ({BookingId}) cancelled by the organizer", booking.PublicBookingNumber, booking.Id);
        var refund = refundId is { } id ? RefundView.From(await _db.Refunds.AsNoTracking().SingleAsync(r => r.Id == id, cancellationToken)) : null;
        return new OrganizerCancellationView(BookingView.From(booking), refund);
    }

    /// <summary>
    /// The booking's event was cancelled: cancel it on the event's behalf. A paid booking is refunded
    /// in full whatever the event's policy (the organizer cancelled, not the attendee); its tickets are
    /// voided; an unpaid hold is released. No receipt is sent: everyone holding a booking already got
    /// the event's cancellation email, and the refund sends its own. False if it was no longer active.
    /// </summary>
    public async Task<bool> CancelForCancelledEventAsync(Guid bookingId, string eventTitle, CancellationToken cancellationToken)
    {
        try
        {
            var (booking, _) = await CancelAsync(
                ct => _db.Bookings.Include(b => b.Items).Include(b => b.History).AsSplitQuery()
                    .SingleOrDefaultAsync(b => b.Id == bookingId, ct),
                BookingActor.System, null, $"The event \"{eventTitle}\" was cancelled by its organizer.",
                (_, payment) => payment.Refundable, cancellationToken, notify: false);
            _logger.LogInformation("Booking {BookingNumber} cancelled with its event", booking.PublicBookingNumber);
            return true;
        }
        catch (DomainException ex) when (ex.Code is ErrorCodes.InvalidStatusTransition)
        {
            return false; // already cancelled or expired meanwhile
        }
    }

    /// <summary>
    /// What an attendee's own cancellation gives back: only for a booking that was confirmed (paid), the
    /// policy's percentage of the amount paid, rounded down, less what was already refunded.
    /// </summary>
    public static decimal PolicyRefund(Booking booking, Payment payment)
    {
        ArgumentNullException.ThrowIfNull(booking);
        ArgumentNullException.ThrowIfNull(payment);
        if (booking.Policy.RefundPercent <= 0)
        {
            return 0m;
        }
        var due = Currencies.RoundDown(payment.Amount * booking.Policy.RefundPercent / 100m, payment.CurrencyCode);
        return Math.Clamp(due - payment.RefundedAmount, 0m, payment.Refundable);
    }

    /// <summary>
    /// Cancels the loaded booking, moves its inventory and records the refund due, all in one
    /// transaction; then sends the refund (outside it, as the provider is slow and may be down).
    /// </summary>
    private async Task<(Booking Booking, Guid? RefundId)> CancelAsync(
        Func<CancellationToken, Task<Booking?>> load, BookingActor actor, Guid? actorUserId, string? reason,
        Func<Booking, Payment, decimal> refundDue, CancellationToken cancellationToken, bool notify = true)
    {
        Booking? cancelled = null;
        Guid? refundId = null;
        try
        {
            await _transactions.InTransactionAsync(async ct =>
            {
                _db.ChangeTracker.Clear(); // a retried attempt starts clean
                refundId = null;
                var booking = await load(ct) ?? throw new DomainException(ErrorCodes.NotFound, "Booking not found.", ErrorType.NotFound);
                var now = _clock.GetUtcNow();
                var wasConfirmed = booking.Status == BookingStatus.Confirmed;
                if (booking.Status == BookingStatus.PaymentReview)
                {
                    _logger.LogWarning("Booking {BookingNumber} under payment review is being cancelled; its payment needs reconciling by a person",
                        booking.PublicBookingNumber);
                }
                var transition = booking.Cancel(now, actor, actorUserId, reason);

                var refund = wasConfirmed ? await RefundFor(booking, actor, refundDue, now, ct) : null;
                if (wasConfirmed)
                {
                    await _tickets.VoidAsync(booking.Id, $"Booking cancelled ({booking.CancellationReason ?? "no reason given"}).", now, ct);
                }
                if (actor == BookingActor.Organizer)
                {
                    _audit.Record(AuditActions.BookingCancelledByOrganizer, nameof(Booking), booking.Id,
                        new { Status = transition.From.ToString() },
                        new { Status = transition.To.ToString(), Reason = booking.CancellationReason, RefundAmount = refund?.Amount });
                }
                if (notify)
                {
                    await _notifications.BookingCancelledAsync(booking, actor, refund, wasPaid: wasConfirmed && booking.PaymentRequired, ct);
                }
                await _db.SaveChangesAsync(ct); // version checks: fails if the booking or payment changed meanwhile
                refundId = refund?.Id;

                var lines = booking.Items.Select(i => new CapacityLine(i.TicketTypeId, i.EventSlotId, i.Quantity)).ToList();
                switch (transition.Effect)
                {
                    case InventoryEffect.ReleaseReserved:
                        await _inventory.ReleaseReservationAsync(booking.EventId, lines, booking.Id, booking.PublicBookingNumber, ct);
                        break;
                    case InventoryEffect.ReleaseConfirmed:
                        await _inventory.ReleaseConfirmedAsync(booking.EventId, lines, booking.Id, booking.PublicBookingNumber, ct);
                        break;
                }
                cancelled = booking;
                return true;
            }, cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            throw new DomainException(
                ErrorCodes.StaleVersion, "This booking was just updated (for example, paid, refunded or expired). Reload it and try again.",
                ErrorType.Conflict);
        }

        if (refundId is { } id)
        {
            await _refunds.SendAsync(id, cancellationToken); // never throws for provider trouble; retried later if needed
        }
        return (cancelled!, refundId);
    }

    private async Task<Refund?> RefundFor(
        Booking booking, BookingActor actor, Func<Booking, Payment, decimal> refundDue, DateTimeOffset now, CancellationToken ct)
    {
        var payment = await _db.Payments.SingleOrDefaultAsync(p => p.BookingId == booking.Id && Paid.Contains(p.Status), ct);
        if (payment is null)
        {
            if (booking.PaymentRequired)
            {
                _logger.LogWarning("Booking {BookingNumber} was cancelled without a paid payment to refund; a person should check it",
                    booking.PublicBookingNumber);
            }
            return null;
        }
        if (payment.Status == PaymentStatus.RefundPending)
        {
            throw new DomainException(ErrorCodes.RefundNotAllowed,
                "A refund for this booking is still in progress. Try again once it has finished.", ErrorType.Conflict);
        }

        var amount = refundDue(booking, payment);
        if (amount <= 0m)
        {
            return null;
        }
        var why = actor switch
        {
            BookingActor.Organizer => $"Booking {booking.PublicBookingNumber} cancelled by the organizer.",
            BookingActor.System => $"Booking {booking.PublicBookingNumber} cancelled because its event was cancelled.",
            _ => $"Booking {booking.PublicBookingNumber} cancelled by the attendee.",
        };
        var refund = payment.RequestRefund(amount, why, actor, now);
        _db.Refunds.Add(refund);
        return refund;
    }
}
