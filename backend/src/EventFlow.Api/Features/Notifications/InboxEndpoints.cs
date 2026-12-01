using EventFlow.Api.Features.Events;
using EventFlow.Application.Common;
using EventFlow.Application.Notifications;
using FastEndpoints;

namespace EventFlow.Api.Features.Notifications;

public sealed record InboxItemResponse(Guid Id, string Type, string Title, string Body, string? Link, DateTimeOffset CreatedAtUtc, DateTimeOffset? ReadAtUtc)
{
    public static InboxItemResponse From(InboxItemView v) => new(v.Id, v.Type, v.Title, v.Body, v.Link, v.CreatedAtUtc, v.ReadAtUtc);
}

public sealed record InboxResponse(PageResponse<InboxItemResponse> Page, int UnreadCount);

public sealed class ListInboxRequest
{
    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;

    public bool Unread { get; set; }
}

/// <summary>My in-app notifications (PRD §15.9, FR-NTF-08).</summary>
public sealed class ListInboxEndpoint : Endpoint<ListInboxRequest, InboxResponse>
{
    private readonly IInboxService _inbox;
    private readonly ICurrentUser _currentUser;

    public ListInboxEndpoint(IInboxService inbox, ICurrentUser currentUser)
    {
        _inbox = inbox;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/notifications");
        Version(1);
        Description(b => b.WithTags("Notifications"));
        Summary(s =>
        {
            s.Summary = "My notifications, newest first.";
            s.Description = $"unread=true for unread only. Paged: page, pageSize (max {PageRequest.MaxPageSize}). link is a path within the web app.";
        });
    }

    public override async Task HandleAsync(ListInboxRequest req, CancellationToken ct)
    {
        var inbox = await _inbox.ListAsync(_currentUser.RequireUserId(), new PageRequest(req.Page, req.PageSize), req.Unread, ct);
        await Send.OkAsync(new InboxResponse(PageResponse.From(inbox.Items, InboxItemResponse.From), inbox.UnreadCount), ct);
    }
}

public sealed record UnreadCountResponse(int Count);

public sealed class UnreadCountEndpoint : EndpointWithoutRequest<UnreadCountResponse>
{
    private readonly IInboxService _inbox;
    private readonly ICurrentUser _currentUser;

    public UnreadCountEndpoint(IInboxService inbox, ICurrentUser currentUser)
    {
        _inbox = inbox;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/notifications/unread-count");
        Version(1);
        Description(b => b.WithTags("Notifications"));
        Summary(s => s.Summary = "How many of my notifications are unread (for the bell).");
    }

    public override async Task HandleAsync(CancellationToken ct) =>
        await Send.OkAsync(new UnreadCountResponse(await _inbox.UnreadCountAsync(_currentUser.RequireUserId(), ct)), ct);
}

public sealed class NotificationIdRequest
{
    public Guid NotificationId { get; set; }
}

public sealed class MarkReadEndpoint : Endpoint<NotificationIdRequest, InboxItemResponse>
{
    private readonly IInboxService _inbox;
    private readonly ICurrentUser _currentUser;

    public MarkReadEndpoint(IInboxService inbox, ICurrentUser currentUser)
    {
        _inbox = inbox;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Post("/notifications/{notificationId:guid}/read");
        Version(1);
        Description(b => b.WithTags("Notifications").ProducesProblemDetails(StatusCodes.Status404NotFound));
        Summary(s => s.Summary = "Mark one of my notifications read (repeating it changes nothing).");
    }

    public override async Task HandleAsync(NotificationIdRequest req, CancellationToken ct) =>
        await Send.OkAsync(InboxItemResponse.From(await _inbox.MarkReadAsync(_currentUser.RequireUserId(), req.NotificationId, ct)), ct);
}

public sealed record MarkAllReadResponse(int Marked);

public sealed class MarkAllReadEndpoint : EndpointWithoutRequest<MarkAllReadResponse>
{
    private readonly IInboxService _inbox;
    private readonly ICurrentUser _currentUser;

    public MarkAllReadEndpoint(IInboxService inbox, ICurrentUser currentUser)
    {
        _inbox = inbox;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Post("/notifications/read-all");
        Version(1);
        Description(b => b.WithTags("Notifications"));
        Summary(s => s.Summary = "Mark all my notifications read.");
    }

    public override async Task HandleAsync(CancellationToken ct) =>
        await Send.OkAsync(new MarkAllReadResponse(await _inbox.MarkAllReadAsync(_currentUser.RequireUserId(), ct)), ct);
}
