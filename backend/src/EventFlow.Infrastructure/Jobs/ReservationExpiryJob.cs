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
