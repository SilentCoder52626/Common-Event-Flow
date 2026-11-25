using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Catalog;

public sealed class EventPolicyService : IEventPolicyService
{
    private readonly AppDbContext _db;
    private readonly IEventAccessGuard _access;
    private readonly IAuditTrail _audit;
    private readonly ILogger<EventPolicyService> _logger;

    public EventPolicyService(AppDbContext db, IEventAccessGuard access, IAuditTrail audit, ILogger<EventPolicyService> logger)
    {
        _db = db;
        _access = access;
        _audit = audit;
        _logger = logger;
    }

    public async Task<EventPolicyView> GetAsync(Guid organizerUserId, Guid eventId, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(organizerUserId, eventId, EventOperation.View, cancellationToken);
        return ToView(await CurrentAsync(_db, eventId, cancellationToken));
    }

    public async Task<EventPolicyView> UpdateAsync(
        Guid organizerUserId, Guid eventId, int? expectedVersion, PolicyDetails details, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(organizerUserId, eventId, EventOperation.EditDetails, cancellationToken);

        var status = await _db.Events.Where(e => e.Id == eventId).Select(e => e.Status).SingleAsync(cancellationToken);
        if (EventStatusRules.IsFinal(status))
        {
            throw new DomainException(
                ErrorCodes.EventNotEditable, $"A {status.ToString().ToLowerInvariant()} event cannot be changed.", ErrorType.BusinessRule);
        }

        if (expectedVersion is null)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "Send the policy version you last loaded.", ErrorType.Validation,
                new Dictionary<string, string[]> { ["version"] = ["Required: the policy 'version' you are editing."] });
        }

        var current = await CurrentAsync(_db, eventId, cancellationToken);
        if (current.Version != expectedVersion)
        {
            throw StaleVersion();
        }

        var next = current.Next(details);
        _db.EventPolicies.Add(next);
        _audit.Record(AuditActions.EventPolicyChanged, nameof(Event), eventId, Snapshot(current), Snapshot(next));
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // The unique (event, version) index: someone saved the same next version first.
            _db.Entry(next).State = EntityState.Detached;
            throw StaleVersion();
        }

        _logger.LogInformation("Policy of event {EventId} changed to version {Version}", eventId, next.Version);
        return ToView(next);
    }

    /// <summary>The newest version. Every event has one from creation on.</summary>
    internal static async Task<EventPolicy> CurrentAsync(AppDbContext db, Guid eventId, CancellationToken cancellationToken) =>
        await db.EventPolicies.AsNoTracking()
            .Where(p => p.EventId == eventId)
            .OrderByDescending(p => p.Version)
            .FirstOrDefaultAsync(cancellationToken)
        ?? throw new InvalidOperationException($"Event {eventId} has no policy.");

    private static EventPolicyView ToView(EventPolicy p) => EventMappings.ToPolicyView(p);

    private static object Snapshot(EventPolicy p) => new
    {
        version = p.Version,
        attendeeCancellationAllowed = p.AttendeeCancellationAllowed,
        cancellationDeadlineHours = p.CancellationDeadlineHours,
        refundPercent = p.RefundPercent,
        organizerMayCancelBookings = p.OrganizerMayCancelBookings,
        releaseInventoryOnCancellation = p.ReleaseInventoryOnCancellation,
        termsLength = p.Terms?.Length ?? 0,
    };

    private static DomainException StaleVersion() => new(
        ErrorCodes.StaleVersion,
        "The policy was changed since you opened it. Reload to see the latest version, then reapply your edit.",
        ErrorType.Conflict);
}
