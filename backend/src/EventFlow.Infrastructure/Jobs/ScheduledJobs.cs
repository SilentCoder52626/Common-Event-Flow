namespace EventFlow.Infrastructure.Jobs;

/// <summary>
/// A unit of recurring background work (PRD §11.3). Jobs keep their state in the database and must be
/// safe to run twice and on several API instances at once; the runner adds no locking of its own.
/// </summary>
public interface IScheduledJob
{
    /// <summary>Does one batch of work. Returns true if there is probably more waiting, to run again at once.</summary>
    Task<bool> RunOnceAsync(CancellationToken cancellationToken);
}

/// <summary>Background job settings ("Jobs" section).</summary>
public sealed class JobOptions
{
    public const string SectionName = "Jobs";

    /// <summary>Off only where another process runs the jobs, or for tests.</summary>
    public bool Enabled { get; set; } = true;

    public ReservationExpiryJobOptions ReservationExpiry { get; set; } = new();

    public PaymentReconciliationJobOptions PaymentReconciliation { get; set; } = new();
}

public sealed class PaymentReconciliationJobOptions
{
    /// <summary>How often to ask providers about payments that are still open.</summary>
    public int IntervalSeconds { get; set; } = 60;

    public int BatchSize { get; set; } = 50;
}

public sealed class ReservationExpiryJobOptions
{
    /// <summary>How often to look for unpaid bookings past their deadline. Places come free at most this late.</summary>
    public int IntervalSeconds { get; set; } = 30;

    /// <summary>Bookings per batch; a full batch runs the next one at once.</summary>
    public int BatchSize { get; set; } = 100;
}
