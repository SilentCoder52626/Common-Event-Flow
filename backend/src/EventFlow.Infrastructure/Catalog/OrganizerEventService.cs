using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common;
using EventFlow.Domain.Common.Errors;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Catalog;

public sealed class OrganizerEventService : IOrganizerEventService
{
    private const int SlugAttempts = 3;

    private readonly AppDbContext _db;
    private readonly TimeProvider _clock;
    private readonly ILogger<OrganizerEventService> _logger;

    public OrganizerEventService(AppDbContext db, TimeProvider clock, ILogger<OrganizerEventService> logger)
    {
        _db = db;
        _clock = clock;
        _logger = logger;
    }

    public async Task<OrganizerEventView> CreateDraftAsync(
        Guid organizerUserId, EventDraftDetails details, CancellationToken cancellationToken)
    {
        var draft = Event.CreateDraft(organizerUserId, details, _clock.GetUtcNow());

        var category = await _db.EventCategories.AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == draft.CategoryId, cancellationToken);
        if (category is null || !category.IsActive)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The event has invalid fields.",
                ErrorType.Validation,
                new Dictionary<string, string[]> { ["categoryId"] = ["Choose one of the available categories."] });
        }

        _db.Events.Add(draft);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await _db.SaveChangesAsync(cancellationToken);
                break;
            }
            catch (DbUpdateException) when (attempt < SlugAttempts)
            {
                // A slug collision is practically impossible (random suffix) but must not fail the
                // request; any other database error is rethrown.
                if (!await SlugTakenAsync(draft.Slug, cancellationToken))
                {
                    throw;
                }
                draft.RegenerateSlug();
            }
        }

        _logger.LogInformation("Draft event {EventId} created by organizer {UserId}", draft.Id, organizerUserId);
        return ToView(draft, category);
    }

    public async Task<OrganizerEventView> GetAsync(Guid organizerUserId, Guid eventId, CancellationToken cancellationToken)
    {
        // Filtering by owner means another organizer's event looks exactly like a missing one.
        // Phase 2.4 replaces this with resource-based authorization (403 FORBIDDEN_EVENT_ACCESS).
        var found = await (
                from e in _db.Events.AsNoTracking()
                join c in _db.EventCategories.AsNoTracking() on e.CategoryId equals c.Id
                where e.Id == eventId && e.OrganizerUserId == organizerUserId
                select new { Event = e, Category = c })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "Event not found.", ErrorType.NotFound);

        return ToView(found.Event, found.Category);
    }

    public async Task<PagedResult<OrganizerEventSummary>> ListAsync(
        Guid organizerUserId, PageRequest page, CancellationToken cancellationToken)
    {
        var query =
            from e in _db.Events.AsNoTracking()
            join c in _db.EventCategories.AsNoTracking() on e.CategoryId equals c.Id
            where e.OrganizerUserId == organizerUserId
            select new { e.Id, e.Slug, e.Title, e.Status, e.Mode, CategoryName = c.Name, e.TimeZoneId, e.StartsAtUtc };

        var total = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderBy(e => e.StartsAtUtc).ThenBy(e => e.Id)
            .Skip(page.Skip).Take(page.PageSize)
            .ToListAsync(cancellationToken);

        var items = rows
            .Select(r => new OrganizerEventSummary(
                r.Id, r.Slug, r.Title, r.Status, r.Mode, r.CategoryName, r.TimeZoneId, Instant(r.StartsAtUtc, r.TimeZoneId)))
            .ToList();
        return new PagedResult<OrganizerEventSummary>(items, page.Page, page.PageSize, total);
    }

    private Task<bool> SlugTakenAsync(string slug, CancellationToken cancellationToken) =>
        _db.Events.AsNoTracking().AnyAsync(e => e.Slug == slug, cancellationToken);

    private static OrganizerEventView ToView(Event e, EventCategory category) => new(
        e.Id,
        e.Slug,
        e.Title,
        e.Summary,
        e.Description,
        new CategoryRef(category.Id, category.Name, category.Slug),
        e.Format,
        e.Mode,
        e.Status,
        e.TimeZoneId,
        Instant(e.StartsAtUtc, e.TimeZoneId),
        Instant(e.EndsAtUtc, e.TimeZoneId),
        e.BookingOpensAtUtc is { } opens ? Instant(opens, e.TimeZoneId) : null,
        e.BookingClosesAtUtc is { } closes ? Instant(closes, e.TimeZoneId) : null,
        e.Capacity,
        e.BookingModel,
        e.SlotCapacityPolicy,
        e.CreatedAtUtc,
        e.UpdatedAtUtc,
        Convert.ToBase64String(e.RowVersion));

    private static EventInstant Instant(DateTimeOffset utc, string timeZoneId)
    {
        var zone = EventTime.FindZone(timeZoneId) ?? TimeZoneInfo.Utc;
        return new EventInstant(utc.ToUniversalTime(), EventTime.ToLocal(utc, zone));
    }
}
