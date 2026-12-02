using System.Text.Json;
using EventFlow.Application.Common;

namespace EventFlow.Application.Admin;

/// <summary>The audit log for administrators (FR-ADM-06). Read only.</summary>
public interface IAuditLogService
{
    /// <summary>Newest first.</summary>
    Task<PagedResult<AuditLogRecord>> SearchAsync(AuditLogQuery query, PageRequest page, CancellationToken cancellationToken);

    /// <summary>Every action name recorded so far, for filtering.</summary>
    Task<IReadOnlyList<string>> ActionsAsync(CancellationToken cancellationToken);
}

/// <summary>All optional. From/To are instants; To is exclusive.</summary>
public sealed record AuditLogQuery(
    string? Action = null,
    string? EntityType = null,
    Guid? EntityId = null,
    Guid? ActorUserId = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null);

/// <summary>One entry. Before/After are the recorded snapshots (null when none), already stripped of secrets.</summary>
public sealed record AuditLogRecord(
    Guid Id,
    DateTimeOffset AtUtc,
    string Action,
    string EntityType,
    Guid EntityId,
    Guid? ActorUserId,
    string? ActorName,
    string? ActorEmail,
    string? CorrelationId,
    JsonElement? Before,
    JsonElement? After);
