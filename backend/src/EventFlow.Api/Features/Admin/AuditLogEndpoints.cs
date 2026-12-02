using EventFlow.Api.Features.Events;
using EventFlow.Api.Infrastructure.Authorization;
using EventFlow.Application.Admin;
using EventFlow.Application.Common;
using FastEndpoints;

namespace EventFlow.Api.Features.Admin;

public sealed class ListAuditLogRequest
{
    public string? Action { get; set; }

    public string? EntityType { get; set; }

    public Guid? EntityId { get; set; }

    public Guid? ActorUserId { get; set; }

    public DateTimeOffset? From { get; set; }

    public DateTimeOffset? To { get; set; }

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 50;
}

/// <summary>The audit log (FR-ADM-06, PRD §15.10).</summary>
public sealed class ListAuditLogEndpoint : Endpoint<ListAuditLogRequest, PageResponse<AuditLogRecord>>
{
    private readonly IAuditLogService _audit;

    public ListAuditLogEndpoint(IAuditLogService audit) => _audit = audit;

    public override void Configure()
    {
        Get("/admin/audit-logs");
        Version(1);
        Policies(AuthorizationPolicies.Admin);
        Description(b => b.WithTags("Admin"));
        Summary(s =>
        {
            s.Summary = "Browse the audit log.";
            s.Description =
                "Filters, all optional: action (e.g. event.moderated), entityType (Event, User, Payment…), entityId, actorUserId, " +
                $"from/to (ISO instants; to exclusive). Newest first; page, pageSize (max {PageRequest.MaxPageSize}). before/after " +
                "are the recorded snapshots, with secrets already removed.";
        });
    }

    public override async Task HandleAsync(ListAuditLogRequest req, CancellationToken ct)
    {
        var page = await _audit.SearchAsync(
            new AuditLogQuery(req.Action, req.EntityType, req.EntityId, req.ActorUserId, req.From, req.To), new PageRequest(req.Page, req.PageSize), ct);
        await Send.OkAsync(PageResponse.From(page, r => r), ct);
    }
}

public sealed class ListAuditActionsEndpoint : EndpointWithoutRequest<IReadOnlyList<string>>
{
    private readonly IAuditLogService _audit;

    public ListAuditActionsEndpoint(IAuditLogService audit) => _audit = audit;

    public override void Configure()
    {
        Get("/admin/audit-logs/actions");
        Version(1);
        Policies(AuthorizationPolicies.Admin);
        Description(b => b.WithTags("Admin"));
        Summary(s => s.Summary = "The action names recorded so far, for the audit log's filter.");
    }

    public override async Task HandleAsync(CancellationToken ct) => await Send.OkAsync(await _audit.ActionsAsync(ct), ct);
}
