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

    public NotificationDeliveryJobOptions NotificationDelivery { get; set; } = new();

    public EventCancellationJobOptions EventCancellation { get; set; } = new();
}

public sealed class EventCancellationJobOptions
{
    /// <summary>How often to look for bookings of cancelled events still to cancel and refund.</summary>
    public int IntervalSeconds { get; set; } = 15;

    /// <summary>Bookings per batch (each in its own transaction); a full batch runs the next one at once.</summary>
    public int BatchSize { get; set; } = 50;
}

public sealed class NotificationDeliveryJobOptions
{
    /// <summary>How often to look for notifications to send. An email goes out at most this long after it is queued.</summary>
    public int IntervalSeconds { get; set; } = 5;

    /// <summary>Notifications per batch; a full batch runs the next one at once.</summary>
    public int BatchSize { get; set; } = 20;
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
