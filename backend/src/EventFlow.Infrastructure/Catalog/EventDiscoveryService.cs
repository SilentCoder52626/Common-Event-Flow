using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Media;
using EventFlow.Domain.Catalog;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.Infrastructure.Catalog;

public sealed class EventDiscoveryService : IEventDiscoveryService
{
    private readonly AppDbContext _db;
    private readonly TimeProvider _clock;

    public EventDiscoveryService(AppDbContext db, TimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<PagedResult<EventCard>> SearchAsync(
        EventSearchCriteria criteria, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        ArgumentNullException.ThrowIfNull(page);

        var query = EventSearchQuery.Build(_db, criteria.Normalize(), _clock.GetUtcNow());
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
}
