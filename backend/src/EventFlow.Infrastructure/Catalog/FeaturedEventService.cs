using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Catalog;

public sealed class FeaturedEventService : IFeaturedEventService
{
    private readonly AppDbContext _db;
    private readonly IAuditTrail _audit;
    private readonly TimeProvider _clock;
    private readonly ILogger<FeaturedEventService> _logger;

    public FeaturedEventService(AppDbContext db, IAuditTrail audit, TimeProvider clock, ILogger<FeaturedEventService> logger)
    {
        _db = db;
        _audit = audit;
        _clock = clock;
        _logger = logger;
    }

    public async Task<IReadOnlyList<FeaturedEventView>> ListAsync(CancellationToken cancellationToken)
    {
        var rows = await (
                from f in _db.FeaturedEvents.AsNoTracking()
                join e in _db.Events.AsNoTracking() on f.EventId equals e.Id
                orderby f.FeaturedAtUtc descending, e.Id
                select new { Pick = f, Event = e })
            .ToListAsync(cancellationToken);

        var now = _clock.GetUtcNow();
        return rows.Select(r => ToView(r.Pick, r.Event, now)).ToList();
    }

    public async Task<FeaturedEventView> FeatureAsync(Guid eventId, Guid adminUserId, CancellationToken cancellationToken)
    {
        var evt = await _db.Events.AsNoTracking().SingleOrDefaultAsync(e => e.Id == eventId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "Event not found.", ErrorType.NotFound);
        var now = _clock.GetUtcNow();

        var existing = await _db.FeaturedEvents.AsNoTracking().SingleOrDefaultAsync(f => f.EventId == eventId, cancellationToken);
        if (existing is not null)
        {
            return ToView(existing, evt, now);
        }

        var pick = FeaturedEvent.Create(evt, adminUserId, now);
        _db.FeaturedEvents.Add(pick);
        _audit.Record(AuditActions.EventFeatured, nameof(Event), eventId, after: new { pick.FeaturedAtUtc });
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Two administrators featured it at the same moment: the primary key let one through.
            _db.ChangeTracker.Clear();
            existing = await _db.FeaturedEvents.AsNoTracking().SingleOrDefaultAsync(f => f.EventId == eventId, cancellationToken);
            if (existing is null)
            {
                throw;
            }
            return ToView(existing, evt, now);
        }

        _logger.LogInformation("Event {EventId} featured by {AdminUserId}", eventId, adminUserId);
        return ToView(pick, evt, now);
    }

    public async Task<bool> UnfeatureAsync(Guid eventId, CancellationToken cancellationToken)
    {
        var pick = await _db.FeaturedEvents.SingleOrDefaultAsync(f => f.EventId == eventId, cancellationToken);
        if (pick is null)
        {
            return false;
        }

        _db.FeaturedEvents.Remove(pick);
        _audit.Record(AuditActions.EventUnfeatured, nameof(Event), eventId, before: new { pick.FeaturedAtUtc });
        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Event {EventId} no longer featured", eventId);
        return true;
    }

    private static FeaturedEventView ToView(FeaturedEvent pick, Event evt, DateTimeOffset now) => new(
        evt.Id,
        evt.Slug,
        evt.Title,
        evt.Status,
        EventMappings.Instant(evt.StartsAtUtc, evt.TimeZoneId),
        pick.FeaturedAtUtc,
        IsListed: evt.Status == EventStatus.Published && evt.PublishedAtUtc is not null && evt.Moderation == EventModeration.None && evt.EndsAtUtc > now);
}
