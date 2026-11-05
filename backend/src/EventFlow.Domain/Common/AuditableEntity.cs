namespace EventFlow.Domain.Common;

/// <summary>Base class for domain entities with a GUID key and audit fields.</summary>
public abstract class AuditableEntity : IAuditableEntity
{
    public Guid Id { get; protected set; } = Guid.NewGuid();

    public DateTimeOffset CreatedAtUtc { get; set; }

    public Guid? CreatedByUserId { get; set; }

    public DateTimeOffset? UpdatedAtUtc { get; set; }

    public Guid? UpdatedByUserId { get; set; }
}
