using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Media;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Identity;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.Infrastructure.Catalog;

public sealed class EventDiscoveryService : IEventDiscoveryService
{
    /// <summary>Statuses a once-published event can be in and still have a public page.</summary>
    private static readonly EventStatus[] PublicPageStatuses = [EventStatus.Published, EventStatus.Cancelled, EventStatus.Completed];

    private readonly AppDbContext _db;
    private readonly TimeProvider _clock;

    public EventDiscoveryService(AppDbContext db, TimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public Task<PagedResult<EventCard>> SearchAsync(
        EventSearchCriteria criteria, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        ArgumentNullException.ThrowIfNull(page);

        return CardsAsync(EventSearchQuery.Build(_db, criteria.Normalize(), _clock.GetUtcNow()), page, cancellationToken);
    }

    public async Task<PublicEventView> GetBySlugAsync(string slug, CancellationToken cancellationToken)
    {
        var key = slug?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(key) || key.Length > Event.SlugMaxLength)
        {
            throw NotFound("Event not found.");
        }

        // Drafts and unpublished events answer exactly like unknown slugs, so their existence does not leak.
        var evt = await _db.Events.AsNoTracking()
            .SingleOrDefaultAsync(e => e.Slug == key && PublicPageStatuses.Contains(e.Status) && e.PublishedAtUtc != null, cancellationToken)
            ?? throw NotFound("Event not found.");

        var category = await _db.EventCategories.AsNoTracking().SingleAsync(c => c.Id == evt.CategoryId, cancellationToken);
        var media = await _db.EventMedia.AsNoTracking().Where(m => m.EventId == evt.Id).ToListAsync(cancellationToken);
        var policy = await _db.EventPolicies.AsNoTracking()
            .Where(p => p.EventId == evt.Id)
            .OrderByDescending(p => p.Version)
            .FirstOrDefaultAsync(cancellationToken);
        var organizer = await (
                from p in _db.OrganizerProfiles.AsNoTracking()
                join u in _db.Users on p.UserId equals u.Id
                where p.UserId == evt.OrganizerUserId && u.Status == UserStatus.Active
                select new PublicOrganizerRef(p.Id, p.DisplayName, p.LogoUrl))
            .SingleOrDefaultAsync(cancellationToken);

        return EventMappings.ToPublicView(evt, category, media, policy, organizer);
    }

    public async Task<PagedResult<EventCard>> ListOrganizerEventsAsync(
        Guid organizerId, OrganizerEventsPeriod period, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);

        // Same rule as the public profile: suspended or deactivated organizers are not found.
        var isPublic = await (
                from p in _db.OrganizerProfiles
                join u in _db.Users on p.UserId equals u.Id
                where p.Id == organizerId && u.Status == UserStatus.Active
                select p.Id)
            .AnyAsync(cancellationToken);
        if (!isPublic)
        {
            throw NotFound("Organizer not found.");
        }

        var now = _clock.GetUtcNow();
        var query = period switch
        {
            OrganizerEventsPeriod.Upcoming => EventSearchQuery.Build(_db, new EventSearchCriteria(OrganizerId: organizerId), now),
            OrganizerEventsPeriod.Past => EventSearchQuery.PastByOrganizer(_db, organizerId, now),
            _ => throw new ArgumentOutOfRangeException(nameof(period), period, "Unknown period."),
        };
        return await CardsAsync(query, page, cancellationToken);
    }

    /// <summary>One page of listing cards: counts, pages, then adds category, cover and organizer name.</summary>
    private async Task<PagedResult<EventCard>> CardsAsync(
        IQueryable<EventSearchRow> query, PageRequest page, CancellationToken cancellationToken)
    {
        var total = await query.CountAsync(cancellationToken);
        var rows = await query
            .Skip(page.Skip).Take(page.PageSize)
            .Select(r => new
            {
                Row = r,
                Category = _db.EventCategories.Where(c => c.Id == r.Event.CategoryId)
                    .Select(c => new CategoryRef(c.Id, c.Name, c.Slug)).FirstOrDefault(),
                Cover = _db.EventMedia.Where(m => m.EventId == r.Event.Id && m.Kind == EventMediaKind.Cover)
                    .Select(m => m.StorageKey).FirstOrDefault(),
                Organizer = _db.OrganizerProfiles.Where(p => p.UserId == r.Event.OrganizerUserId)
                    .Select(p => p.DisplayName).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        var cards = rows.Select(x =>
        {
            var e = x.Row.Event;
            return new EventCard(
                e.Id, e.Slug, e.Title, e.Summary,
                x.Category ?? new CategoryRef(e.CategoryId, string.Empty, string.Empty),
                e.Format, e.Mode, e.TimeZoneId,
                EventMappings.Instant(e.StartsAtUtc, e.TimeZoneId), EventMappings.Instant(e.EndsAtUtc, e.TimeZoneId),
                e.Venue?.City, e.Venue?.CountryCode,
                x.Cover is null ? null : MediaUrls.For(x.Cover),
                x.Row.MinPrice, x.Row.MinPrice is null ? null : x.Row.CurrencyCode,
                x.Row.HasAvailability, x.Organizer);
        }).ToList();

        return new PagedResult<EventCard>(cards, page.Page, page.PageSize, total);
    }

    private static DomainException NotFound(string message) => new(ErrorCodes.NotFound, message, ErrorType.NotFound);
}
