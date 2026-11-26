using EventFlow.Domain.Common;

namespace EventFlow.Infrastructure.Audit;

/// <summary>One audit record (PRD §12.7). Append-only: never updated or deleted by the application.</summary>
public sealed class AuditEntry : IAppendOnly
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>The signed-in user who caused the change; null for system activity (operator commands, jobs).</summary>
    public Guid? ActorUserId { get; set; }

    public string Action { get; set; } = string.Empty;

    public string EntityType { get; set; } = string.Empty;

    public Guid EntityId { get; set; }

    /// <summary>Request trace id, matching the traceId users see in error messages.</summary>
    public string? CorrelationId { get; set; }

    public string? BeforeJson { get; set; }

    public string? AfterJson { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
}
