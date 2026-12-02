using EventFlow.Application.Catalog;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Inventory;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.Infrastructure.Catalog;

/// <summary>An event with the per-event facts that search filters and cards need, computed in SQL.</summary>
public sealed class EventSearchRow
{
    public required Event Event { get; init; }

    public decimal? MinPrice { get; init; }

    public string? CurrencyCode { get; init; }

    public bool HasAvailability { get; init; }
}

/// <summary>
/// Builds the public search as one SQL query (FR-DIS-01..03). Every filter is a plain composable
/// LINQ condition, so the database does the work and the indexes on (Status, StartsAtUtc),
/// CategoryId and venue City apply.
/// </summary>
public static class EventSearchQuery
{
    private const char LikeEscape = '\\';

    public static IQueryable<EventSearchRow> Build(AppDbContext db, EventSearchCriteria c, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(c);

        // Published, not held back by an administrator, and not yet over (or overlapping the requested range).
        var from = c.From ?? now;
        var events = db.Events.AsNoTracking()
            .Where(e => e.Status == EventStatus.Published && e.PublishedAtUtc != null && e.Moderation == EventModeration.None && e.EndsAtUtc > from);
        if (c.To is { } to)
        {
            events = events.Where(e => e.StartsAtUtc < to);
        }

        if (c.Text is { } text)
        {
            var pattern = $"%{EscapeLike(text)}%";
            events = events.Where(e =>
                EF.Functions.Like(e.Title, pattern, LikeEscape.ToString())
                || (e.Summary != null && EF.Functions.Like(e.Summary, pattern, LikeEscape.ToString())));
        }
        if (c.CategorySlug is { } slug)
        {
            events = events.Where(e => db.EventCategories.Any(cat => cat.Id == e.CategoryId && cat.Slug == slug));
        }
        if (c.City is { } city)
        {
            var exact = EscapeLike(city); // LIKE without wildcards: an exact, case-insensitive match
            events = events.Where(e => e.Venue != null && EF.Functions.Like(e.Venue.City, exact, LikeEscape.ToString()));
        }
        if (c.CountryCode is { } country)
        {
            events = events.Where(e => e.Venue != null && e.Venue.CountryCode == country);
        }
        if (c.Modes is { Count: > 0 } modes)
        {
            events = events.Where(e => modes.Contains(e.Mode));
        }
        if (c.OrganizerId is { } organizerId)
        {
            events = events.Where(e => db.OrganizerProfiles.Any(p => p.Id == organizerId && p.UserId == e.OrganizerUserId));
        }

        var rows = WithListingFacts(db, events, now);

        rows = c.Price switch
        {
            PriceFilter.Free => rows.Where(r => r.MinPrice == 0),
            PriceFilter.Paid => rows.Where(r => r.MinPrice > 0),
            _ => rows,
        };
        if (c.AvailableOnly)
        {
            rows = rows.Where(r => r.HasAvailability);
        }

        return rows.OrderBy(r => r.Event.StartsAtUtc).ThenBy(r => r.Event.Id);
    }

    /// <summary>
    /// An organizer's events that have ended, most recent first: published ones and those the
    /// organizer marked completed. Cancelled events are left out of the history.
    /// </summary>
    public static IQueryable<EventSearchRow> PastByOrganizer(AppDbContext db, Guid organizerId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(db);

        var events = db.Events.AsNoTracking()
            .Where(e => (e.Status == EventStatus.Published || e.Status == EventStatus.Completed)
                && e.PublishedAtUtc != null
                && e.Moderation == EventModeration.None
                && e.EndsAtUtc <= now
                && db.OrganizerProfiles.Any(p => p.Id == organizerId && p.UserId == e.OrganizerUserId));

        return WithListingFacts(db, events, now).OrderByDescending(r => r.Event.StartsAtUtc).ThenBy(r => r.Event.Id);
    }

    /// <summary>A home-page list (FR-DIS-08), in its own order. Published events only.</summary>
    public static IQueryable<EventSearchRow> Listing(AppDbContext db, EventListing listing, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(db);

        var published = db.Events.AsNoTracking()
            .Where(e => e.Status == EventStatus.Published && e.PublishedAtUtc != null && e.Moderation == EventModeration.None);
        var ordered = listing switch
        {
            EventListing.Featured => published
                .Where(e => e.EndsAtUtc > now)
                .Join(db.FeaturedEvents, e => e.Id, f => f.EventId, (e, f) => new { e, f.FeaturedAtUtc })
                .OrderByDescending(x => x.FeaturedAtUtc).ThenBy(x => x.e.Id)
                .Select(x => x.e),
            EventListing.Upcoming => published
                .Where(e => e.StartsAtUtc > now)
                .OrderBy(e => e.StartsAtUtc).ThenBy(e => e.Id),
            EventListing.Popular => published
                .Where(e => e.EndsAtUtc > now)
                // Confirmed places. Independent slot sessions skip the event counter (see
                // CapacityCalculator.UsesEventCounter), so their slots are summed instead.
                .Select(e => new
                {
                    e,
                    Booked = e.BookingModel == BookingModel.SlotsOnly && e.SlotCapacityPolicy == SlotCapacityPolicy.IndependentSessions
                        ? db.EventSlots.Where(s => s.EventId == e.Id).Sum(s => s.ConfirmedQuantity)
                        : e.ConfirmedQuantity,
                })
                .Where(x => x.Booked > 0)
                .OrderByDescending(x => x.Booked).ThenBy(x => x.e.StartsAtUtc).ThenBy(x => x.e.Id)
                .Select(x => x.e),
            _ => throw new ArgumentOutOfRangeException(nameof(listing), listing, "Unknown listing."),
        };
        return WithListingFacts(db, ordered, now);
    }

    /// <summary>Adds the cheapest price, its currency and whether anything can be booked now.</summary>
    private static IQueryable<EventSearchRow> WithListingFacts(AppDbContext db, IQueryable<Event> events, DateTimeOffset now) =>
        events.Select(e => new EventSearchRow
        {
            Event = e,
            // Price: slot-only events price their slots; otherwise the ticket sets the price.
            MinPrice = e.BookingModel == BookingModel.SlotsOnly
                ? db.EventSlots
                    .Where(s => s.EventId == e.Id && s.Status != SlotStatus.Cancelled && s.Price != null)
                    .Min(s => s.Price)
                : db.TicketTypes
                    .Where(t => t.EventId == e.Id && (t.Status == TicketStatus.Active || t.Status == TicketStatus.Paused))
                    .Min(t => (decimal?)t.Price),
            CurrencyCode = e.BookingModel == BookingModel.SlotsOnly
                ? db.EventSlots.Where(s => s.EventId == e.Id && s.CurrencyCode != null).Select(s => s.CurrencyCode).FirstOrDefault()
                : db.TicketTypes.Where(t => t.EventId == e.Id).Select(t => t.CurrencyCode).FirstOrDefault(),
            HasAvailability =
                // The booking window is open (it opens on publication and closes at the start by default) ...
                (e.BookingOpensAtUtc ?? e.PublishedAtUtc) <= now
                && (e.BookingClosesAtUtc ?? e.StartsAtUtc) > now
                // ... the event has room ...
                && (e.Capacity == null || e.Capacity - e.ReservedQuantity - e.ConfirmedQuantity > 0)
                // ... and what attendees must choose is on sale with room for at least a minimum order.
                && (e.BookingModel == BookingModel.SlotsOnly
                    || db.TicketTypes.Any(t => t.EventId == e.Id
                        && t.Status == TicketStatus.Active
                        && (t.SalesStartAtUtc == null || t.SalesStartAtUtc <= now)
                        && (t.SalesEndAtUtc == null || t.SalesEndAtUtc > now)
                        && t.AllocatedQuantity - t.ReservedQuantity - t.ConfirmedQuantity >= t.MinPerOrder))
                && (e.BookingModel == BookingModel.TicketsOnly
                    || db.EventSlots.Any(s => s.EventId == e.Id
                        && s.Status == SlotStatus.Open
                        && (s.SalesStartAtUtc == null || s.SalesStartAtUtc <= now)
                        && (s.SalesEndAtUtc ?? s.StartsAtUtc) > now
                        && s.Capacity - s.ReservedQuantity - s.ConfirmedQuantity >= s.MinPerOrder)),
        });

    /// <summary>Makes user text literal inside a LIKE pattern.</summary>
    public static string EscapeLike(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value
            .Replace(LikeEscape.ToString(), $"{LikeEscape}{LikeEscape}", StringComparison.Ordinal)
            .Replace("%", $"{LikeEscape}%", StringComparison.Ordinal)
            .Replace("_", $"{LikeEscape}_", StringComparison.Ordinal)
            .Replace("[", $"{LikeEscape}[", StringComparison.Ordinal);
    }
}
