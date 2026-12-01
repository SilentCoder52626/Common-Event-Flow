using System.Text.Json;
using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Infrastructure.Inventory;
using EventFlow.Infrastructure.Notifications;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Catalog;

public sealed class OrganizerEventService : IOrganizerEventService
{
    private const int SlugAttempts = 3;

    private readonly AppDbContext _db;
    private readonly IEventAccessGuard _access;
    private readonly IAuditTrail _audit;
    private readonly TimeProvider _clock;
    private readonly BookingNotifications _notifications;
    private readonly ILogger<OrganizerEventService> _logger;

    public OrganizerEventService(
        AppDbContext db, IEventAccessGuard access, IAuditTrail audit, TimeProvider clock, BookingNotifications notifications,
        ILogger<OrganizerEventService> logger)
    {
        _notifications = notifications;
        _db = db;
        _access = access;
        _audit = audit;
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
        _db.EventPolicies.Add(EventPolicy.CreateDefault(draft.Id)); // every event has a policy from the start
        _audit.Record(AuditActions.EventCreated, nameof(Event), draft.Id, after: DetailsSnapshot(draft));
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
        await _access.EnsureAsync(organizerUserId, eventId, EventOperation.View, cancellationToken);

        var found = await (
                from e in _db.Events.AsNoTracking()
                join c in _db.EventCategories on e.CategoryId equals c.Id
                where e.Id == eventId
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

    public async Task<OrganizerEventView> UpdateDetailsAsync(
        Guid organizerUserId, Guid eventId, EventDraftDetails details, string? version, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(organizerUserId, eventId, EventOperation.EditDetails, cancellationToken);

        if (!Guid.TryParseExact(version, "N", out var expected))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "Send the version you last loaded.", ErrorType.Validation,
                new Dictionary<string, string[]> { ["version"] = ["Required: the 'version' from the event you are editing."] });
        }

        var evt = await _db.Events.SingleOrDefaultAsync(e => e.Id == eventId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "Event not found.", ErrorType.NotFound);

        if (evt.ConcurrencyStamp != expected)
        {
            throw StaleVersion();
        }

        // Make the UPDATE conditional on the version the editor saw, so a change that lands
        // between this read and the save is also caught.
        _db.Entry(evt).Property(e => e.ConcurrencyStamp).OriginalValue = expected;

        var before = DetailsSnapshot(evt);
        var scheduleChanged = evt.UpdateDetails(details, _clock.GetUtcNow());
        RecordChanges(AuditActions.EventDetailsUpdated, evt.Id, before, DetailsSnapshot(evt));
        if (scheduleChanged && evt.PublishedAtUtc is not null)
        {
            await _notifications.EventChangedAsync(evt, "time", cancellationToken); // FR-NTF-04: material schedule change
        }

        var category = await _db.EventCategories.AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == evt.CategoryId, cancellationToken);
        var categoryChanged = _db.Entry(evt).Property(e => e.CategoryId).IsModified;
        if (category is null || (categoryChanged && !category.IsActive))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The event has invalid fields.", ErrorType.Validation,
                new Dictionary<string, string[]> { ["categoryId"] = ["Choose one of the available categories."] });
        }

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw StaleVersion();
        }
        catch (DbUpdateException ex) when (InventoryConstraintViolation.Translate(ex) is { } tooLow)
        {
            throw tooLow;
        }

        if (scheduleChanged)
        {
            // Attendees are notified of material schedule changes in Phase 8.2 (FR-EVT-14).
            _logger.LogWarning("Schedule of published event {EventId} changed", eventId);
        }
        _logger.LogInformation("Event {EventId} details updated", eventId);
        return ToView(evt, category);
    }

    public async Task<OrganizerEventView> PublishAsync(Guid organizerUserId, Guid eventId, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(organizerUserId, eventId, EventOperation.Publish, cancellationToken);
        return await ChangeStatusAsync(eventId, async evt =>
        {
            var hasProfile = await _db.OrganizerProfiles.AnyAsync(p => p.UserId == evt.OrganizerUserId, cancellationToken);
            var categoryActive = await _db.EventCategories.AnyAsync(c => c.Id == evt.CategoryId && c.IsActive, cancellationToken);
            var tickets = await _db.TicketTypes.AsNoTracking().Where(t => t.EventId == evt.Id).ToListAsync(cancellationToken);
            var slots = await _db.EventSlots.AsNoTracking().Where(s => s.EventId == evt.Id).ToListAsync(cancellationToken);
            evt.Publish(_clock.GetUtcNow(), new PublishContext(hasProfile, categoryActive, tickets, slots));
        }, cancellationToken);
    }

    public async Task<OrganizerEventView> UnpublishAsync(Guid organizerUserId, Guid eventId, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(organizerUserId, eventId, EventOperation.Publish, cancellationToken);
        return await ChangeStatusAsync(eventId, evt => { evt.Unpublish(); return Task.CompletedTask; }, cancellationToken);
    }

    public async Task<OrganizerEventView> CancelAsync(
        Guid organizerUserId, Guid eventId, string? reason, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(organizerUserId, eventId, EventOperation.Cancel, cancellationToken);
        // Attendee notifications and refunds attach to this in Phase 8.4 (FR-EVT-14, §13.6).
        return await ChangeStatusAsync(eventId, async evt =>
        {
            evt.Cancel(reason, _clock.GetUtcNow());
            await _notifications.EventCancelledAsync(evt, cancellationToken); // FR-NTF-04, saved with the cancellation
        }, cancellationToken);
    }

    public async Task<OrganizerEventView> CompleteAsync(Guid organizerUserId, Guid eventId, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(organizerUserId, eventId, EventOperation.Publish, cancellationToken);
        return await ChangeStatusAsync(eventId, evt => { evt.Complete(_clock.GetUtcNow()); return Task.CompletedTask; }, cancellationToken);
    }

    /// <summary>
    /// Loads the event (tracked), applies a status change and saves. The rowversion makes two
    /// simultaneous changes impossible: the second gets 409 instead of overwriting the first.
    /// </summary>
    private async Task<OrganizerEventView> ChangeStatusAsync(
        Guid eventId, Func<Event, Task> change, CancellationToken cancellationToken)
    {
        var evt = await _db.Events.SingleOrDefaultAsync(e => e.Id == eventId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "Event not found.", ErrorType.NotFound);
        var from = evt.Status;

        await change(evt);
        _audit.Record(
            AuditActions.EventStatusChanged, nameof(Event), evt.Id,
            before: new { status = from },
            after: new { status = evt.Status, reason = evt.Status == EventStatus.Cancelled ? evt.CancellationReason : null });

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw StaleVersion();
        }

        _logger.LogInformation("Event {EventId} moved from {From} to {To}", eventId, from, evt.Status);

        var category = await _db.EventCategories.AsNoTracking().SingleAsync(c => c.Id == evt.CategoryId, cancellationToken);
        return ToView(evt, category);
    }

    public async Task<OrganizerEventView> SetLocationAsync(
        Guid organizerUserId, Guid eventId, EventMode? mode, VenueDetails? venue, OnlineAccessDetails? online,
        CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(organizerUserId, eventId, EventOperation.EditDetails, cancellationToken);

        // Tracked query on its own: AsNoTracking anywhere in a query applies to the whole query,
        // and an untracked event would silently lose the venue/online row changes below.
        var evt = await _db.Events.SingleOrDefaultAsync(e => e.Id == eventId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "Event not found.", ErrorType.NotFound);

        var before = LocationSnapshot(evt);
        evt.SetLocation(mode, venue, online);
        var after = LocationSnapshot(evt);
        RecordChanges(AuditActions.EventLocationUpdated, evt.Id, before, after);
        if (evt.PublishedAtUtc is not null && JsonSerializer.Serialize(before) != JsonSerializer.Serialize(after))
        {
            await _notifications.EventChangedAsync(evt, "place", cancellationToken);
        }

        // Venue and online access live in their own tables. When only they change, mark the event
        // modified too, so its update time and concurrency version still move forward.
        var eventEntry = _db.Entry(evt);
        eventEntry.DetectChanges();
        if (eventEntry.State == EntityState.Unchanged)
        {
            eventEntry.State = EntityState.Modified;
        }

        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Location of event {EventId} updated ({Mode})", eventId, evt.Mode);

        var category = await _db.EventCategories.AsNoTracking().SingleAsync(c => c.Id == evt.CategoryId, cancellationToken);
        return ToView(evt, category);
    }

    private void RecordChanges(
        string action, Guid eventId, IReadOnlyDictionary<string, object?> before, IReadOnlyDictionary<string, object?> after)
    {
        var (changedBefore, changedAfter) = AuditDiff.Changes(before, after);
        if (changedAfter is not null)
        {
            _audit.Record(action, nameof(Event), eventId, changedBefore, changedAfter);
        }
    }

    /// <summary>Audit view of an event's details. The description is recorded by length only.</summary>
    private static Dictionary<string, object?> DetailsSnapshot(Event e) => new()
    {
        ["title"] = e.Title,
        ["summary"] = e.Summary,
        ["descriptionLength"] = e.Description?.Length ?? 0,
        ["categoryId"] = e.CategoryId,
        ["format"] = e.Format,
        ["mode"] = e.Mode,
        ["timeZoneId"] = e.TimeZoneId,
        ["startsAtUtc"] = e.StartsAtUtc,
        ["endsAtUtc"] = e.EndsAtUtc,
        ["bookingOpensAtUtc"] = e.BookingOpensAtUtc,
        ["bookingClosesAtUtc"] = e.BookingClosesAtUtc,
        ["capacity"] = e.Capacity,
        ["bookingModel"] = e.BookingModel,
        ["slotCapacityPolicy"] = e.SlotCapacityPolicy,
    };

    /// <summary>Audit view of the location. The private join link is never recorded, only whether it changed.</summary>
    private static Dictionary<string, object?> LocationSnapshot(Event e) => new()
    {
        ["mode"] = e.Mode,
        ["venueName"] = e.Venue?.VenueName,
        ["venueAddress"] = e.Venue?.AddressLine,
        ["venueCity"] = e.Venue?.City,
        ["venueCountry"] = e.Venue?.CountryCode,
        ["onlinePlatform"] = e.Online?.Platform,
        ["joinLinkFingerprint"] = e.Online?.JoinUrl is { } url ? Fingerprint(url) : null,
    };

    /// <summary>Short one-way fingerprint: shows that a value changed without revealing it.</summary>
    private static string Fingerprint(string value) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value)))[..8].ToLowerInvariant();

    private static DomainException StaleVersion() => new(
        ErrorCodes.StaleVersion,
        "This event was changed since you opened it. Reload to see the latest version, then reapply your edit.",
        ErrorType.Conflict);

    private Task<bool> SlugTakenAsync(string slug, CancellationToken cancellationToken) =>
        _db.Events.AsNoTracking().AnyAsync(e => e.Slug == slug, cancellationToken);

    private OrganizerEventView ToView(Event e, EventCategory category)
    {
        // Small, per-event lists (cover + at most 10 gallery images; the newest policy version).
        var media = _db.EventMedia.AsNoTracking().Where(m => m.EventId == e.Id).ToList();
        var policy = _db.EventPolicies.AsNoTracking().Where(p => p.EventId == e.Id).OrderByDescending(p => p.Version).FirstOrDefault();
        // The publish checklist covers tickets and slots too, so organizers see problems before publishing.
        var tickets = _db.TicketTypes.AsNoTracking().Where(t => t.EventId == e.Id).ToList();
        var slots = _db.EventSlots.AsNoTracking().Where(s => s.EventId == e.Id).ToList();
        return EventMappings.ToOrganizerView(e, category, media, policy, e.MissingForPublish(tickets, slots));
    }

    private static EventInstant Instant(DateTimeOffset utc, string timeZoneId) => EventMappings.Instant(utc, timeZoneId);
}
