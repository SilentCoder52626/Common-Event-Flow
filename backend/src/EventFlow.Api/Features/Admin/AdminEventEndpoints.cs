using EventFlow.Api.Features.Events;
using EventFlow.Api.Infrastructure.Authorization;
using EventFlow.Application.Admin;
using EventFlow.Application.Common;
using EventFlow.Domain.Catalog;
using FastEndpoints;

namespace EventFlow.Api.Features.Admin;

public sealed record AdminEventResponse(
    Guid Id,
    string Title,
    string Slug,
    EventStatus Status,
    EventModeration Moderation,
    string? ModerationReason,
    DateTimeOffset? ModeratedAtUtc,
    EventInstantResponse StartsAt,
    Guid OrganizerUserId,
    string OrganizerName,
    string OrganizerEmail,
    int ConfirmedPlaces,
    DateTimeOffset CreatedAtUtc)
{
    public static AdminEventResponse From(AdminEventRow e) => new(
        e.Id, e.Title, e.Slug, e.Status, e.Moderation, e.ModerationReason, e.ModeratedAtUtc, EventInstantResponse.From(e.StartsAt),
        e.OrganizerUserId, e.OrganizerName, e.OrganizerEmail, e.ConfirmedPlaces, e.CreatedAtUtc);
}

public sealed class ListAdminEventsRequest
{
    /// <summary>Part of the title, or of the organizer's name or email.</summary>
    public string? Search { get; set; }

    public EventStatus? Status { get; set; }

    public EventModeration? Moderation { get; set; }

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;
}

/// <summary>Every event on the platform (FR-ADM-02).</summary>
public sealed class ListAdminEventsEndpoint : Endpoint<ListAdminEventsRequest, PageResponse<AdminEventResponse>>
{
    private readonly IAdminEventService _events;

    public ListAdminEventsEndpoint(IAdminEventService events) => _events = events;

    public override void Configure()
    {
        Get("/admin/events");
        Version(1);
        Policies(AuthorizationPolicies.Admin);
        Description(b => b.WithTags("Admin"));
        Summary(s =>
        {
            s.Summary = "Search all events, drafts included.";
            s.Description =
                "search: part of the title or the organizer's name/email. status, moderation (None, Hidden, Suspended). " +
                $"Newest first; page, pageSize (max {PageRequest.MaxPageSize}). confirmedPlaces: places in confirmed bookings.";
        });
    }

    public override async Task HandleAsync(ListAdminEventsRequest req, CancellationToken ct)
    {
        var page = await _events.SearchAsync(new AdminEventQuery(req.Search, req.Status, req.Moderation), new PageRequest(req.Page, req.PageSize), ct);
        await Send.OkAsync(PageResponse.From(page, AdminEventResponse.From), ct);
    }
}

public sealed class ModerateEventRequest
{
    public Guid EventId { get; set; }

    /// <summary>Hide, Suspend, Restore or Remove.</summary>
    public ModerationAction Action { get; set; }

    public string? Reason { get; set; }
}

/// <summary>Hide, suspend, restore or remove an event (FR-ADM-03, PRD §15.10).</summary>
public sealed class ModerateEventEndpoint : Endpoint<ModerateEventRequest, AdminEventResponse>
{
    private readonly IAdminEventService _events;
    private readonly ICurrentUser _currentUser;

    public ModerateEventEndpoint(IAdminEventService events, ICurrentUser currentUser)
    {
        _events = events;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Post("/admin/events/{eventId:guid}/moderate");
        Version(1);
        Policies(AuthorizationPolicies.Admin);
        Description(b => b
            .WithTags("Admin")
            .ProducesProblemDetails(StatusCodes.Status404NotFound)
            .ProducesProblemDetails(StatusCodes.Status409Conflict));
        Summary(s =>
        {
            s.Summary = "Moderate an event.";
            s.Description =
                "action: Hide (out of search and listings, still bookable by link), Suspend (off the public site, no bookings, " +
                "the organizer cannot republish; issued tickets stay valid), Restore (lift either), Remove (cancel it: bookings " +
                "are refunded in full and holders told). reason (10-500 characters) is required, audited and sent to the " +
                "organizer. 409 when the event is already in that state or cannot be cancelled.";
        });
    }

    public override async Task HandleAsync(ModerateEventRequest req, CancellationToken ct) =>
        await Send.OkAsync(AdminEventResponse.From(
            await _events.ModerateAsync(_currentUser.RequireUserId(), req.EventId, req.Action, req.Reason, ct)), ct);
}
