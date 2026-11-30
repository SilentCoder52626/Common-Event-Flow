using EventFlow.Application.Bookings;
using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Inventory;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Identity;
using EventFlow.Domain.Inventory;
using EventFlow.Infrastructure.Catalog;
using EventFlow.Infrastructure.Inventory;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Bookings;

public sealed class BookingService : IBookingService
{
    private const int NumberAttempts = 3;

    private readonly AppDbContext _db;
    private readonly IBookingPricingService _pricing;
    private readonly IInventoryReservationService _inventory;
    private readonly IInventoryCounterStore _transactions;
    private readonly TimeProvider _clock;
    private readonly BookingOptions _options;
    private readonly ILogger<BookingService> _logger;

    public BookingService(
        AppDbContext db, IBookingPricingService pricing, IInventoryReservationService inventory, IInventoryCounterStore transactions,
        TimeProvider clock, IOptions<BookingOptions> options, ILogger<BookingService> logger)
    {
        _db = db;
        _pricing = pricing;
        _inventory = inventory;
        _transactions = transactions;
        _clock = clock;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<(BookingView Booking, bool Replayed)> CreateAsync(
        Guid userId, CreateBookingCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var key = RequireKey(command.IdempotencyKey);
        var lines = command.Lines ?? [];

        // FR-BKG-13: a retried submission gets the booking it already made.
        if (await FindByKeyAsync(userId, key, cancellationToken) is { } earlier)
        {
            return (Replay(earlier, command, lines), true);
        }

        var booker = await _db.Users.AsNoTracking()
            .Where(u => u.Id == userId && u.Status == UserStatus.Active)
            .Select(u => new Booker(u.Id, u.Name, u.Email!))
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new DomainException(ErrorCodes.Unauthenticated, "Sign in to book.", ErrorType.Unauthorized);

        var now = _clock.GetUtcNow();
        var evt = await _db.Events.AsNoTracking().SingleOrDefaultAsync(e => e.Id == command.EventId, cancellationToken);
        EnsureEventOpen(evt, now);

        // Prices, and that each line fits the event's booking model and refers to its public tickets and slots.
        var quote = await _pricing.QuoteAsync(evt!.Id, lines, userId, cancellationToken);
        var tickets = await _db.TicketTypes.AsNoTracking().Where(t => t.EventId == evt.Id).ToListAsync(cancellationToken);
        var slots = await _db.EventSlots.AsNoTracking().Where(s => s.EventId == evt.Id).ToListAsync(cancellationToken);
        EnsureOnSale(evt, quote.Lines, tickets, slots, now);
        var limits = new Limits(
            tickets.ToDictionary(t => t.Id, t => new OrderLimit(t.Name, t.MinPerOrder, t.MaxPerOrder)),
            slots.ToDictionary(s => s.Id, s => new OrderLimit(s.Name, s.MinPerOrder, s.MaxPerOrder)));
        BookingLimits.EnsurePerOrder(quote.Lines, limits.Tickets, limits.Slots);

        var form = await AttendeeFormService.LoadAsync(_db, evt.Id, tracked: false, cancellationToken) ?? AttendeeForm.Default(evt.Id);
        var attendees = AttendeeCapture.Build(
            form.Mode, form.ActiveQuestions, booker, quote.Lines.Select(l => l.Quantity).ToList(), command.Attendees);

        var policy = await _db.EventPolicies.AsNoTracking()
            .Where(p => p.EventId == evt.Id)
            .OrderByDescending(p => p.Version)
            .FirstAsync(cancellationToken);
        var startsAt = quote.Lines.Where(l => l.EventSlotId is not null)
            .Select(l => slots.First(s => s.Id == l.EventSlotId).StartsAtUtc)
            .DefaultIfEmpty(evt.StartsAtUtc)
            .Min();

        var draft = new BookingDraft(
            userId, evt.Id, quote.CurrencyCode, key, startsAt, BookingPolicy.From(policy), quote.ToBookingLines(), attendees,
            quote.DiscountAmount, quote.FeeAmount, quote.TaxAmount);
        var (booking, effect) = Booking.Create(draft, now, _options.ReservationHold);
        var capacity = quote.Lines.Select(l => new CapacityLine(l.TicketTypeId, l.EventSlotId, l.Quantity)).ToList();

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await SaveWithInventoryAsync(booking, effect, capacity, quote.Lines, limits, now, cancellationToken);
                break;
            }
            catch (DomainException)
            {
                // The same checkout, sent twice at once, may already have the places (this attempt then
                // found them "sold out" to itself). The retry gets that booking, not the error.
                _db.ChangeTracker.Clear();
                if (await FindByKeyAsync(userId, key, cancellationToken) is { } winner)
                {
                    return (Replay(winner, command, lines), true);
                }
                throw;
            }
            catch (DbUpdateException)
            {
                // Nothing was kept: the transaction rolled back the counters, ledger rows and booking.
                _db.ChangeTracker.Clear();
                if (await FindByKeyAsync(userId, key, cancellationToken) is { } concurrent)
                {
                    // The same checkout was submitted twice at once and the other request won.
                    return (Replay(concurrent, command, lines), true);
                }
                if (attempt >= NumberAttempts)
                {
                    throw;
                }
                booking.RegenerateNumber(); // the only other unique value: a (very rare) number clash
            }
        }

        _logger.LogInformation(
            "Booking {BookingNumber} ({BookingId}) created for event {EventId}: {Places} places, {Status}, {Total} {Currency}",
            booking.PublicBookingNumber, booking.Id, evt.Id, booking.Places, booking.Status, booking.TotalAmount, booking.CurrencyCode);
        return (BookingView.From(booking), false);
    }

    public async Task<PagedResult<BookingSummaryView>> ListMineAsync(Guid userId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        var mine = _db.Bookings.AsNoTracking().Where(b => b.UserId == userId);
        var total = await mine.CountAsync(cancellationToken);
        var rows = await (
                from b in mine
                join e in _db.Events.AsNoTracking() on b.EventId equals e.Id
                orderby b.CreatedAtUtc descending, b.Id
                select new
                {
                    b.Id,
                    b.PublicBookingNumber,
                    b.Status,
                    b.EventId,
                    e.Title,
                    e.Slug,
                    e.TimeZoneId,
                    e.StartsAtUtc,
                    Places = b.Items.Sum(i => i.Quantity),
                    b.TotalAmount,
                    b.CurrencyCode,
                    b.ExpiresAtUtc,
                    b.CreatedAtUtc,
                })
            .Skip(page.Skip).Take(page.PageSize)
            .ToListAsync(cancellationToken);

        var items = rows.Select(r => new BookingSummaryView(
            r.Id, r.PublicBookingNumber, r.Status, r.EventId, r.Title, r.Slug, r.TimeZoneId,
            EventMappings.Instant(r.StartsAtUtc, r.TimeZoneId), r.Places, r.TotalAmount, r.CurrencyCode,
            r.Status == BookingStatus.PendingPayment ? r.ExpiresAtUtc : null, r.CreatedAtUtc)).ToList();
        return new PagedResult<BookingSummaryView>(items, page.Page, page.PageSize, total);
    }

    public async Task<BookingDetailView> GetMineAsync(Guid userId, Guid bookingId, CancellationToken cancellationToken)
    {
        var booking = await LoadMineAsync(userId, bookingId, tracked: false, cancellationToken);
        return await DetailAsync(booking, cancellationToken);
    }

    public async Task<BookingDetailView> CancelMineAsync(Guid userId, Guid bookingId, string? reason, CancellationToken cancellationToken)
    {
        Booking? cancelled = null;
        try
        {
            await _transactions.InTransactionAsync(async ct =>
            {
                _db.ChangeTracker.Clear(); // a retried attempt starts clean
                var booking = await LoadMineAsync(userId, bookingId, tracked: true, ct);
                var transition = booking.Cancel(_clock.GetUtcNow(), BookingActor.Attendee, userId, reason);
                await _db.SaveChangesAsync(ct); // version check: fails if the booking changed meanwhile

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
                ErrorCodes.StaleVersion, "This booking was just updated (for example, paid or expired). Reload it and try again.",
                ErrorType.Conflict);
        }

        _logger.LogInformation(
            "Booking {BookingNumber} ({BookingId}) cancelled by its attendee", cancelled!.PublicBookingNumber, cancelled.Id);
        return await DetailAsync(cancelled, cancellationToken);
    }

    /// <summary>The user's own booking with everything a detail view needs; anyone else's answers like a missing one.</summary>
    private async Task<Booking> LoadMineAsync(Guid userId, Guid bookingId, bool tracked, CancellationToken cancellationToken)
    {
        var bookings = tracked ? _db.Bookings : _db.Bookings.AsNoTracking();
        return await bookings
            .Include(b => b.Items).Include(b => b.Attendees).ThenInclude(a => a.Answers).Include(b => b.History)
            .AsSplitQuery()
            .SingleOrDefaultAsync(b => b.Id == bookingId && b.UserId == userId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "Booking not found.", ErrorType.NotFound);
    }

    private async Task<BookingDetailView> DetailAsync(Booking booking, CancellationToken cancellationToken)
    {
        var evt = await _db.Events.AsNoTracking().SingleAsync(e => e.Id == booking.EventId, cancellationToken);
        var now = _clock.GetUtcNow();
        var zone = evt.TimeZoneId;

        // Join details are for people holding a confirmed place at an event that is going ahead.
        var online = evt.Online is { } o && booking.Status == BookingStatus.Confirmed && evt.Status != EventStatus.Cancelled
            ? new BookedOnlineAccessView(o.Platform, o.JoinUrl, o.JoinInstructions)
            : null;
        var venue = evt.Venue is { } v
            ? new VenueView(v.VenueName, v.AddressLine, v.City, v.Region, v.CountryCode, v.Latitude, v.Longitude, v.Instructions)
            : null;
        var canCancel = booking.Status switch
        {
            BookingStatus.PendingPayment or BookingStatus.PaymentReview => true,
            BookingStatus.Confirmed => booking.Policy.AttendeeMayCancel(now, booking.StartsAtUtc),
            _ => false,
        };

        return new BookingDetailView(
            BookingView.From(booking),
            new BookedEventView(
                evt.Id, evt.Slug, evt.Title, evt.Status, zone,
                EventMappings.Instant(evt.StartsAtUtc, zone), EventMappings.Instant(evt.EndsAtUtc, zone), evt.Mode, venue, online),
            new BookingPolicyView(
                booking.Policy.Describe(), booking.Policy.RefundPercent, canCancel,
                booking.Status == BookingStatus.Confirmed ? booking.Policy.AttendeeDeadline(booking.StartsAtUtc) : null),
            booking.History.OrderBy(h => h.CreatedAtUtc)
                .Select(h => new BookingStepView(h.OldStatus, h.NewStatus, h.Actor, h.Reason, h.CreatedAtUtc)).ToList(),
            booking.CancelledAtUtc,
            booking.CancellationReason);
    }

    /// <summary>
    /// Counters, ledger rows and the booking: all saved together or not at all. The person's limits are
    /// checked under a lock on (person, event), so two of their bookings at once cannot both slip under them.
    /// </summary>
    private Task<bool> SaveWithInventoryAsync(
        Booking booking, InventoryEffect effect, IReadOnlyList<CapacityLine> capacity, IReadOnlyList<PriceLine> lines, Limits limits,
        DateTimeOffset now, CancellationToken cancellationToken) =>
        _transactions.InTransactionAsync(async ct =>
        {
            _db.ChangeTracker.Clear(); // a retried attempt starts clean
            await _transactions.LockAsync($"booking-limits:{booking.UserId:N}:{booking.EventId:N}", ct);
            var held = await HeldPlacesAsync(booking.UserId, booking.EventId, now, ct);
            BookingLimits.EnsurePerUser(lines, limits.Tickets, limits.Slots, held, _options.MaxPlacesPerUserPerEvent);
            await _inventory.ReserveAsync(booking.EventId, capacity, booking.Id, booking.PublicBookingNumber, ct);
            if (effect == InventoryEffect.ReserveAndConfirm)
            {
                await _inventory.ConfirmAsync(booking.EventId, capacity, booking.Id, booking.PublicBookingNumber, ct);
            }
            _db.Bookings.Add(booking);
            await _db.SaveChangesAsync(ct);
            return true;
        }, cancellationToken);

    /// <summary>
    /// Places the person already holds at the event: confirmed, under payment review, or unpaid with
    /// the hold still running (an unpaid booking past its deadline no longer counts, even before the
    /// expiry job has run).
    /// </summary>
    private async Task<HeldPlaces> HeldPlacesAsync(Guid userId, Guid eventId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var items = await (
                from b in _db.Bookings.AsNoTracking()
                where b.UserId == userId && b.EventId == eventId
                    && (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.PaymentReview
                        || (b.Status == BookingStatus.PendingPayment && b.ExpiresAtUtc > now))
                from i in b.Items
                select new { i.TicketTypeId, i.EventSlotId, i.Quantity })
            .ToListAsync(cancellationToken);
        return new HeldPlaces(
            items.Sum(i => i.Quantity),
            items.Where(i => i.TicketTypeId is not null).GroupBy(i => i.TicketTypeId!.Value).ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity)),
            items.Where(i => i.EventSlotId is not null).GroupBy(i => i.EventSlotId!.Value).ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity)));
    }

    private sealed record Limits(IReadOnlyDictionary<Guid, OrderLimit> Tickets, IReadOnlyDictionary<Guid, OrderLimit> Slots);

    private Task<Booking?> FindByKeyAsync(Guid userId, string key, CancellationToken cancellationToken) =>
        _db.Bookings.AsNoTracking()
            .Include(b => b.Items).Include(b => b.Attendees).ThenInclude(a => a.Answers)
            .AsSplitQuery()
            .SingleOrDefaultAsync(b => b.UserId == userId && b.IdempotencyKey == key, cancellationToken);

    /// <summary>The earlier booking, if this is the same request again; a different request with the same key is refused.</summary>
    private static BookingView Replay(Booking earlier, CreateBookingCommand command, IReadOnlyList<SelectedLine> lines)
    {
        var sameRequest = earlier.EventId == command.EventId
            && earlier.Items.Count == lines.Count
            && earlier.Items.OrderBy(i => i.SortOrder).Zip(lines)
                .All(p => p.First.TicketTypeId == p.Second.TicketTypeId && p.First.EventSlotId == p.Second.EventSlotId && p.First.Quantity == p.Second.Quantity);
        if (!sameRequest)
        {
            throw new DomainException(
                ErrorCodes.DuplicateRequest,
                "This request key was already used for a different booking. Use a new key for a new booking.",
                ErrorType.Conflict);
        }
        return BookingView.From(earlier);
    }

    private static string RequireKey(string? key)
    {
        var trimmed = key?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "Send an idempotency key with the booking.", ErrorType.Validation,
                new Dictionary<string, string[]> { ["idempotencyKey"] = ["Required: a new random key per checkout, reused when retrying it."] });
        }
        return trimmed;
    }

    /// <summary>The event must be published and inside its booking window (PRD §5.4).</summary>
    private static void EnsureEventOpen(Event? evt, DateTimeOffset now)
    {
        var state = evt is null ? EventBookingState.NotPublished : Bookability.ForEvent(evt, now);
        switch (state)
        {
            case EventBookingState.Open:
                return;
            case EventBookingState.NotPublished:
                throw new DomainException(ErrorCodes.NotFound, "Event not found.", ErrorType.NotFound);
            case EventBookingState.NotYetOpen:
                throw new DomainException(ErrorCodes.BookingWindowClosed, "Booking for this event has not opened yet.", ErrorType.BusinessRule);
            case EventBookingState.Closed:
                throw new DomainException(ErrorCodes.BookingWindowClosed, "Booking for this event has closed.", ErrorType.BusinessRule);
            case EventBookingState.Cancelled:
                throw new DomainException(ErrorCodes.EventNotBookable, "This event was cancelled.", ErrorType.BusinessRule);
            default:
                throw new DomainException(ErrorCodes.EventNotBookable, "This event has ended.", ErrorType.BusinessRule);
        }
    }

    /// <summary>
    /// Each chosen ticket and slot must be on sale now (status, sale window). Running out of places is
    /// left to the atomic reservation, which reports it precisely even under concurrent bookings.
    /// </summary>
    private static void EnsureOnSale(Event evt, IReadOnlyList<PriceLine> lines, List<TicketType> tickets, List<EventSlot> slots, DateTimeOffset now)
    {
        var snapshot = InventorySnapshot.From(evt, tickets, slots);
        var errors = new Dictionary<string, string[]>();
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].TicketTypeId is { } ticketId)
            {
                var ticket = tickets.First(t => t.Id == ticketId);
                var state = Bookability.ForTicket(evt, ticket, CapacityCalculator.AvailableForTicket(snapshot, ticketId), now);
                if (Problem(state) is { } message)
                {
                    errors[$"lines[{i}].ticketTypeId"] = [$"{ticket.Name}: {message}"];
                }
            }
            if (lines[i].EventSlotId is { } slotId)
            {
                var slot = slots.First(s => s.Id == slotId);
                var state = Bookability.ForSlot(evt, slot, CapacityCalculator.AvailableForSlot(snapshot, slotId), now);
                if (Problem(state) is { } message)
                {
                    errors[$"lines[{i}].eventSlotId"] = [$"{slot.Name}: {message}"];
                }
            }
        }
        if (errors.Count > 0)
        {
            throw new DomainException(ErrorCodes.NotOnSale, "Some of your choices cannot be booked right now.", ErrorType.BusinessRule, errors);
        }
    }

    private static string? Problem(SaleState state) => state switch
    {
        SaleState.OnSale or SaleState.SoldOut => null, // sold out: reported by the reservation
        SaleState.NotYetOnSale => "sales have not started yet.",
        SaleState.SalesEnded => "sales have ended.",
        SaleState.Paused => "sales are paused.",
        SaleState.Closed => "closed for booking.",
        SaleState.Cancelled => "cancelled.",
        _ => "not available.",
    };
}
