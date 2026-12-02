using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Domain.Catalog;

namespace EventFlow.Application.Admin;

/// <summary>Administrators' view of every event, and moderation (FR-ADM-02/03). Failures throw DomainException.</summary>
public interface IAdminEventService
{
    /// <summary>Events matching the query, newest first, drafts included.</summary>
    Task<PagedResult<AdminEventRow>> SearchAsync(AdminEventQuery query, PageRequest page, CancellationToken cancellationToken);

    /// <summary>
    /// Hides, suspends, restores or removes (cancels, refunding every paid booking) an event, with a
    /// reason. Audited, and the organizer is told.
    /// </summary>
    Task<AdminEventRow> ModerateAsync(Guid adminUserId, Guid eventId, ModerationAction action, string? reason, CancellationToken cancellationToken);
}

public enum ModerationAction
{
    /// <summary>Out of search and listings; reachable by link and bookable.</summary>
    Hide,

    /// <summary>Off the public site and closed to bookings; existing tickets stay valid.</summary>
    Suspend,

    /// <summary>Lifts a hide or suspension.</summary>
    Restore,

    /// <summary>Cancels the event for good, as an organizer cancellation would, refunding paid bookings in full.</summary>
    Remove,
}

/// <summary>Which events to list: Search is part of the title, or the organizer's name or email address.</summary>
public sealed record AdminEventQuery(string? Search = null, EventStatus? Status = null, EventModeration? Moderation = null);

public sealed record AdminEventRow(
    Guid Id,
    string Title,
    string Slug,
    EventStatus Status,
    EventModeration Moderation,
    string? ModerationReason,
    DateTimeOffset? ModeratedAtUtc,
    EventInstant StartsAt,
    Guid OrganizerUserId,
    string OrganizerName,
    string OrganizerEmail,
    int ConfirmedPlaces,
    DateTimeOffset CreatedAtUtc);
