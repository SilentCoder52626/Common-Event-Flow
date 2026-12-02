using EventFlow.Application.Admin;
using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common;
using EventFlow.Domain.Common.Errors;
using EventFlow.Infrastructure.Catalog;
using EventFlow.Infrastructure.Notifications;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Admin;

public sealed class AdminEventService : IAdminEventService
{
    private readonly AppDbContext _db;
    private readonly IAuditTrail _audit;
    private readonly BookingNotifications _notifications;
    private readonly TimeProvider _clock;
    private readonly ILogger<AdminEventService> _logger;

    public AdminEventService(AppDbContext db, IAuditTrail audit, BookingNotifications notifications, TimeProvider clock, ILogger<AdminEventService> logger)
    {
        _db = db;
        _audit = audit;
        _notifications = notifications;
        _clock = clock;
        _logger = logger;
    }

    public async Task<PagedResult<AdminEventRow>> SearchAsync(AdminEventQuery query, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(page);

        var events = _db.Events.AsNoTracking();
        if (query.Status is { } status)
        {
            events = events.Where(e => e.Status == status);
        }
        if (query.Moderation is { } moderation)
        {
            events = events.Where(e => e.Moderation == moderation);
        }
        if (query.Search?.Trim() is { Length: > 0 } text)
        {
            var pattern = $"%{EventSearchQuery.EscapeLike(text[..Math.Min(text.Length, 100)])}%";
            events = events.Where(e =>
                EF.Functions.Like(e.Title, pattern, "\\")
                || _db.Users.Any(u => u.Id == e.OrganizerUserId
                    && (EF.Functions.Like(u.Name, pattern, "\\") || EF.Functions.Like(u.Email!, pattern, "\\"))));
        }

        var total = await events.CountAsync(cancellationToken);
        var rows = await Rows(events.OrderByDescending(e => e.CreatedAtUtc).ThenBy(e => e.Id).Skip(page.Skip).Take(page.PageSize))
            .ToListAsync(cancellationToken);
        return new PagedResult<AdminEventRow>(rows.Select(ToRow).ToList(), page.Page, page.PageSize, total);
    }

    public async Task<AdminEventRow> ModerateAsync(
        Guid adminUserId, Guid eventId, ModerationAction action, string? reason, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(action))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "Choose what to do with the event.", ErrorType.Validation,
                new Dictionary<string, string[]> { ["action"] = ["Hide, Suspend, Restore or Remove."] });
        }
        var why = AdminReason.Require(reason);
        var evt = await _db.Events.SingleOrDefaultAsync(e => e.Id == eventId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "Event not found.", ErrorType.NotFound);
        var before = new { status = evt.Status, moderation = evt.Moderation };
        var now = _clock.GetUtcNow();

        switch (action)
        {
            case ModerationAction.Hide:
                evt.Moderate(EventModeration.Hidden, why, now);
                break;
            case ModerationAction.Suspend:
                evt.Moderate(EventModeration.Suspended, why, now);
                break;
            case ModerationAction.Restore:
                evt.Moderate(EventModeration.None, why, now);
                break;
            case ModerationAction.Remove:
                // The same cancellation an organizer makes: bookings are refunded in full by the
                // cancellation job (Phase 8.4), and everyone holding one is told.
                evt.Cancel(why, now);
                _audit.Record(AuditActions.EventStatusChanged, nameof(Event), evt.Id,
                    before: new { status = before.status }, after: new { status = evt.Status, reason = why });
                await _notifications.EventCancelledAsync(evt, byPlatform: true, cancellationToken);
                break;
        }
        _audit.Record(AuditActions.EventModerated, nameof(Event), evt.Id,
            before,
            after: new { action = action.ToString(), status = evt.Status, moderation = evt.Moderation, reason = why });
        await _notifications.EventModeratedAsync(evt, action, why, cancellationToken);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new DomainException(ErrorCodes.StaleVersion,
                "The event was changed at the same moment. Reload it and try again.", ErrorType.Conflict);
        }
        _logger.LogInformation("Administrator {AdminId} applied {Action} to event {EventId}", adminUserId, action, eventId);

        var row = await Rows(_db.Events.AsNoTracking().Where(e => e.Id == eventId)).SingleAsync(cancellationToken);
        return ToRow(row);
    }

    private sealed record Row(Event Event, string? OrganizerName, string? OrganizerEmail, int ConfirmedPlaces);

    private IQueryable<Row> Rows(IQueryable<Event> events) =>
        from e in events
        join u in _db.Users on e.OrganizerUserId equals u.Id into owners
        from u in owners.DefaultIfEmpty()
        select new Row(
            e,
            _db.OrganizerProfiles.Where(p => p.UserId == e.OrganizerUserId).Select(p => p.DisplayName).FirstOrDefault() ?? u.Name,
            u.Email,
            // Places in confirmed bookings: the same whichever capacity policy the event uses.
            _db.Bookings.Where(b => b.EventId == e.Id && b.Status == BookingStatus.Confirmed).SelectMany(b => b.Items).Sum(i => (int?)i.Quantity) ?? 0);

    private static AdminEventRow ToRow(Row r) => new(
        r.Event.Id, r.Event.Title, r.Event.Slug, r.Event.Status, r.Event.Moderation, r.Event.ModerationReason, r.Event.ModeratedAtUtc,
        EventMappings.Instant(r.Event.StartsAtUtc, r.Event.TimeZoneId), r.Event.OrganizerUserId,
        r.OrganizerName ?? string.Empty, r.OrganizerEmail ?? string.Empty, r.ConfirmedPlaces, r.Event.CreatedAtUtc);
}
