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
    private readonly IPublicCatalogCache _cache;

    public EventDiscoveryService(AppDbContext db, TimeProvider clock, IPublicCatalogCache cache)
    {
        _db = db;
        _clock = clock;
        _cache = cache;
    }

    public Task<PagedResult<EventCard>> SearchAsync(
        EventSearchCriteria criteria, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        ArgumentNullException.ThrowIfNull(page);

        return CardsAsync(EventSearchQuery.Build(_db, criteria.Normalize(), _clock.GetUtcNow()), page, cancellationToken);
    }

    public Task<PublicEventView> GetBySlugAsync(string slug, CancellationToken cancellationToken)
    {
        var key = slug?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(key) || key.Length > Event.SlugMaxLength)
        {
            throw NotFound("Event not found.");
        }

        // Only found events are cached; a miss throws and is looked up again next time.
        return _cache.GetOrLoadAsync($"event:{key}", ct => LoadPageAsync(key, ct), cancellationToken);
    }

    public async Task<PublicAttendeeFormView> GetAttendeeFormAsync(Guid eventId, CancellationToken cancellationToken)
    {
        if (!await _db.Events.AnyAsync(e => e.Id == eventId && e.Status == EventStatus.Published && e.PublishedAtUtc != null && e.Moderation != EventModeration.Suspended, cancellationToken))
        {
            throw NotFound("Event not found.");
        }
        var form = await AttendeeFormService.LoadAsync(_db, eventId, tracked: false, cancellationToken) ?? AttendeeForm.Default(eventId);
        return new PublicAttendeeFormView(form.Mode, form.ActiveQuestions.Select(QuestionView.From).ToList());
    }

    public Task<IReadOnlyList<EventCard>> ListAsync(EventListing listing, int limit, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(listing))
        {
            throw new ArgumentOutOfRangeException(nameof(listing), listing, "Unknown listing.");
        }
        var take = Math.Clamp(limit, 1, EventListings.MaxLimit);

        return _cache.GetOrLoadAsync<IReadOnlyList<EventCard>>(
            $"list:{listing}:{take}",
            ct => CardsAsync(EventSearchQuery.Listing(_db, listing, _clock.GetUtcNow()), 0, take, ct),
            cancellationToken);
    }

    private async Task<PublicEventView> LoadPageAsync(string key, CancellationToken cancellationToken)
    {
        // Drafts, unpublished and suspended events answer exactly like unknown slugs, so their existence does not leak.
        var evt = await _db.Events.AsNoTracking()
            .SingleOrDefaultAsync(
                e => e.Slug == key && PublicPageStatuses.Contains(e.Status) && e.PublishedAtUtc != null && e.Moderation != EventModeration.Suspended,
                cancellationToken)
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

    /// <summary>One page of listing cards with the total count.</summary>
    private async Task<PagedResult<EventCard>> CardsAsync(
        IQueryable<EventSearchRow> query, PageRequest page, CancellationToken cancellationToken)
    {
        var total = await query.CountAsync(cancellationToken);
        var cards = await CardsAsync(query, page.Skip, page.PageSize, cancellationToken);
        return new PagedResult<EventCard>(cards, page.Page, page.PageSize, total);
    }

    /// <summary>Cards for rows skip..skip+take, with category, cover and organizer name added.</summary>
    private async Task<IReadOnlyList<EventCard>> CardsAsync(
        IQueryable<EventSearchRow> query, int skip, int take, CancellationToken cancellationToken)
    {
        var rows = await query
            .Skip(skip).Take(take)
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

        return rows.Select(x =>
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
    }

    private static DomainException NotFound(string message) => new(ErrorCodes.NotFound, message, ErrorType.NotFound);
}
