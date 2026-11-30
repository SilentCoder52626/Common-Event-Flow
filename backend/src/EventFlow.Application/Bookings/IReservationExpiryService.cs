namespace EventFlow.Application.Bookings;

/// <summary>Ends unpaid holds whose time is up (FR-BKG-09, PRD §7.4).</summary>
public interface IReservationExpiryService
{
    /// <summary>
    /// Expires up to <paramref name="batchSize"/> unpaid bookings past their deadline, oldest first,
    /// releasing their places. Safe to run repeatedly and on several instances at once: each booking's
    /// places are released exactly once. Returns how many bookings this call expired.
    /// </summary>
    Task<int> ExpireDueAsync(int batchSize, CancellationToken cancellationToken);
}
