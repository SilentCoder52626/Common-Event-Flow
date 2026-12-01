using EventFlow.Application.Bookings;
using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Jobs;

/// <summary>Releases the places of unpaid bookings whose hold has run out (FR-BKG-09).</summary>
public sealed class ReservationExpiryJob : IScheduledJob
{
    private readonly IReservationExpiryService _expiry;
    private readonly int _batchSize;

    public ReservationExpiryJob(IReservationExpiryService expiry, IOptions<JobOptions> options)
    {
        _expiry = expiry;
        _batchSize = options.Value.ReservationExpiry.BatchSize;
    }

    public async Task<bool> RunOnceAsync(CancellationToken cancellationToken) =>
        await _expiry.ExpireDueAsync(_batchSize, cancellationToken) >= _batchSize;
}

/// <summary>Re-checks open payments with their providers (a lost callback must not strand a paid booking).</summary>
public sealed class PaymentReconciliationJob : IScheduledJob
{
    private readonly EventFlow.Application.Payments.IPaymentReconciliation _reconciliation;
    private readonly int _batchSize;

    public PaymentReconciliationJob(EventFlow.Application.Payments.IPaymentReconciliation reconciliation, IOptions<JobOptions> options)
    {
        _reconciliation = reconciliation;
        _batchSize = options.Value.PaymentReconciliation.BatchSize;
    }

    // One batch per tick: the oldest-checked come first, so each tick moves on to the next ones.
    public async Task<bool> RunOnceAsync(CancellationToken cancellationToken)
    {
        await _reconciliation.RecheckOpenPaymentsAsync(_batchSize, cancellationToken);
        return false;
    }
}

/// <summary>Sends queued notifications that are due, retrying failures on the bounded schedule (FR-NTF-06/07).</summary>
public sealed class NotificationDeliveryJob : IScheduledJob
{
    private readonly EventFlow.Application.Notifications.INotificationDispatcher _dispatcher;
    private readonly int _batchSize;

    public NotificationDeliveryJob(EventFlow.Application.Notifications.INotificationDispatcher dispatcher, IOptions<JobOptions> options)
    {
        _dispatcher = dispatcher;
        _batchSize = options.Value.NotificationDelivery.BatchSize;
    }

    public async Task<bool> RunOnceAsync(CancellationToken cancellationToken) =>
        await _dispatcher.DeliverDueAsync(_batchSize, cancellationToken) >= _batchSize;
}

/// <summary>Cancels and refunds the bookings of cancelled events (PRD §13.6).</summary>
public sealed class EventCancellationJob : IScheduledJob
{
    private readonly EventFlow.Application.Bookings.IEventCancellationProcessor _processor;
    private readonly int _batchSize;

    public EventCancellationJob(EventFlow.Application.Bookings.IEventCancellationProcessor processor, IOptions<JobOptions> options)
    {
        _processor = processor;
        _batchSize = options.Value.EventCancellation.BatchSize;
    }

    public async Task<bool> RunOnceAsync(CancellationToken cancellationToken) =>
        await _processor.ProcessAsync(_batchSize, cancellationToken) >= _batchSize;
}
