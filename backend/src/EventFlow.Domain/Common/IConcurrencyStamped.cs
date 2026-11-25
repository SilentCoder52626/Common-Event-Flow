namespace EventFlow.Domain.Common;

/// <summary>
/// Entities protected against lost updates (PRD §11.5). The stamp changes on every save (set by a
/// save interceptor) and is checked by the database: an UPDATE only succeeds if the stamp is still
/// the one the editor started from. Managed by the application rather than SQL Server rowversion,
/// so it behaves identically in the database and in unit tests.
/// </summary>
public interface IConcurrencyStamped
{
    Guid ConcurrencyStamp { get; }

    void RenewConcurrencyStamp();
}
