using EventFlow.Domain.Payments;

namespace EventFlow.Application.Payments;

/// <summary>Sends refunds to providers and follows them up (FR-PAY-13..15).</summary>
public interface IRefundService
{
    /// <summary>
    /// Sends a recorded refund to its provider (or asks how a sent one is going) and applies the answer.
    /// Never throws for provider trouble: the refund stays in flight and is tried again later. Safe to repeat.
    /// </summary>
    Task<RefundStatus> SendAsync(Guid refundId, CancellationToken cancellationToken);

    /// <summary>Moves on refunds still in flight (unsent, or accepted but unfinished); returns how many it looked at.</summary>
    Task<int> ProgressInFlightAsync(int batchSize, CancellationToken cancellationToken);
}
