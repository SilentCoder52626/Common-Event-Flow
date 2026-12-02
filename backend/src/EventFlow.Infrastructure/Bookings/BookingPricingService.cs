using System.Globalization;
using EventFlow.Application.Bookings;
using EventFlow.Application.Catalog;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Bookings;

public sealed class BookingPricingService : IBookingPricingService
{
    private readonly AppDbContext _db;
    private readonly IDiscountPolicy _discounts;
    private readonly PricingOptions _options;

    public BookingPricingService(AppDbContext db, IDiscountPolicy discounts, IOptions<PricingOptions> options)
    {
        _db = db;
        _discounts = discounts;
        _options = options.Value;
    }

    public async Task<PriceQuote> QuoteAsync(
        Guid eventId, IReadOnlyList<SelectedLine> lines, Guid? userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lines);

        // Only published events can be booked, and not while suspended; others answer like unknown ids.
        var evt = await _db.Events.AsNoTracking()
            .SingleOrDefaultAsync(
                e => e.Id == eventId && e.Status == EventStatus.Published && e.PublishedAtUtc != null && e.Moderation != EventModeration.Suspended,
                cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "Event not found.", ErrorType.NotFound);

        var ticketIds = lines.Where(l => l.TicketTypeId is not null).Select(l => l.TicketTypeId!.Value).Distinct().ToList();
        var slotIds = lines.Where(l => l.EventSlotId is not null).Select(l => l.EventSlotId!.Value).Distinct().ToList();
        // Hidden and inactive tickets are not offered publicly, so they price like unknown ones.
        var tickets = await _db.TicketTypes.AsNoTracking()
            .Where(t => t.EventId == eventId && ticketIds.Contains(t.Id)
                && t.Status != TicketStatus.Hidden && t.Status != TicketStatus.Inactive)
            .ToDictionaryAsync(t => t.Id, cancellationToken);
        var slots = await _db.EventSlots.AsNoTracking()
            .Where(s => s.EventId == eventId && slotIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, cancellationToken);

        var priced = PriceLines(evt, lines, tickets, slots);
        var currency = priced.Currency!;
        var subtotal = priced.Lines.Sum(l => l.LineTotal);
        var discount = await _discounts.FindAsync(new DiscountContext(eventId, userId, currency, priced.Lines, subtotal), cancellationToken);
        return BookingPricer.Price(currency, priced.Lines, _options.RulesFor(currency), discount);
    }

    private static (List<PriceLine> Lines, string? Currency) PriceLines(
        Event evt, IReadOnlyList<SelectedLine> lines, Dictionary<Guid, TicketType> tickets, Dictionary<Guid, EventSlot> slots)
    {
        var errors = new Dictionary<string, string[]>();
        void Fail(string field, string message) => errors.TryAdd(field, [message]);

        if (lines.Count == 0)
        {
            Fail("lines", "Choose at least one ticket or time slot.");
        }
        else if (lines.Count > Booking.MaxLines)
        {
            Fail("lines", $"Choose at most {Booking.MaxLines} different options.");
        }
        if (lines.Sum(l => Math.Max(0, l.Quantity)) > Booking.MaxPlaces)
        {
            Fail("lines", $"A booking can hold at most {Booking.MaxPlaces} places.");
        }

        var priced = new List<PriceLine>();
        var currencies = new HashSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<(Guid?, Guid?)>();
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var at = $"lines[{i}]";
            if (line.Quantity < 1)
            {
                Fail($"{at}.quantity", "Book at least one place.");
            }
            if (!seen.Add((line.TicketTypeId, line.EventSlotId)))
            {
                Fail(at, "This option is chosen twice; change its quantity instead.");
            }

            // The booking model decides what each line needs (PRD §5.2-5.4).
            var needsTicket = evt.BookingModel != BookingModel.SlotsOnly;
            var needsSlot = evt.BookingModel != BookingModel.TicketsOnly;
            TicketType? ticket = null;
            EventSlot? slot = null;
            if (needsTicket && line.TicketTypeId is null)
            {
                Fail($"{at}.ticketTypeId", "Choose a ticket.");
            }
            else if (!needsTicket && line.TicketTypeId is not null)
            {
                Fail($"{at}.ticketTypeId", "This event is booked by time slot; it has no tickets.");
            }
            else if (line.TicketTypeId is { } ticketId && !tickets.TryGetValue(ticketId, out ticket))
            {
                Fail($"{at}.ticketTypeId", "This ticket is not available for this event.");
            }
            if (needsSlot && line.EventSlotId is null)
            {
                Fail($"{at}.eventSlotId", "Choose a time slot.");
            }
            else if (!needsSlot && line.EventSlotId is not null)
            {
                Fail($"{at}.eventSlotId", "This event has no time slots.");
            }
            else if (line.EventSlotId is { } slotId && !slots.TryGetValue(slotId, out slot))
            {
                Fail($"{at}.eventSlotId", "This time slot is not available for this event.");
            }

            // Price only lines that have what they need: the ticket sets the price, and slot-only
            // events price the slot itself (FR-SLT-03).
            var complete = (!needsTicket || ticket is not null) && (!needsSlot || slot is not null);
            if (!complete)
            {
                continue;
            }
            var (price, currency) = ticket is not null ? (ticket.Price, ticket.CurrencyCode) : (slot!.Price, slot.CurrencyCode);
            if (price is null || currency is null)
            {
                Fail(at, "This option has no price yet.");
            }
            else if (line.Quantity >= 1)
            {
                currencies.Add(currency);
                priced.Add(new PriceLine(line.TicketTypeId, line.EventSlotId, Describe(evt, ticket, slot), price.Value, line.Quantity));
            }
        }

        if (errors.Count > 0)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The selection is not valid.", ErrorType.Validation, errors);
        }
        // Publishing guarantees one currency per event; anything else is a data fault, not a user error.
        if (currencies.Count != 1)
        {
            throw new InvalidOperationException($"Event {evt.Id} prices its options in {currencies.Count} currencies.");
        }
        return (priced, currencies.Single());
    }

    /// <summary>"General", "Workshop A · Sat 20 Mar 2027 18:00" or "Conference pass · Workshop A · …", in the event's zone.</summary>
    private static string Describe(Event evt, TicketType? ticket, EventSlot? slot)
    {
        var parts = new List<string>();
        if (ticket is not null)
        {
            parts.Add(ticket.Name);
        }
        if (slot is not null)
        {
            var local = EventMappings.Instant(slot.StartsAtUtc, evt.TimeZoneId).Local;
            parts.Add(slot.Name);
            parts.Add(local.ToString("ddd d MMM yyyy HH:mm", CultureInfo.InvariantCulture));
        }
        var text = string.Join(" · ", parts);
        return text.Length <= BookingItem.DescriptionMaxLength ? text : text[..BookingItem.DescriptionMaxLength];
    }
}
