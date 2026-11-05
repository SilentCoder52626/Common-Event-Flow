namespace EventFlow.Domain.Common;

/// <summary>
/// Records who created and last modified a record, and when (FR-AUD-01). The values are set
/// automatically when changes are saved; application code must not assign them.
/// All timestamps are UTC.
/// </summary>
public interface IAuditableEntity
{
    DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>Null when the record was created by the system or an anonymous request (e.g. registration).</summary>
    Guid? CreatedByUserId { get; set; }

    DateTimeOffset? UpdatedAtUtc { get; set; }

    Guid? UpdatedByUserId { get; set; }
}
