namespace EventFlow.Domain.Payments;

/// <summary>
/// Where a payment is (PRD §7.3, FR-PAY-10). Separate from the booking's status: a booking can be
/// Confirmed while its payment is RefundPending. Free bookings have no payment ("NotRequired").
/// </summary>
public enum PaymentStatus
{
    /// <summary>Created; the payer has not reached the provider yet.</summary>
    Initiated,

    /// <summary>The provider accepted the request; the outcome is not known yet.</summary>
    Pending,

    /// <summary>Verified with the provider: the full amount was paid.</summary>
    Succeeded,

    Failed,

    /// <summary>The payer abandoned or cancelled it at the provider.</summary>
    Cancelled,

    /// <summary>The outcome could not be verified (provider unreachable, unclear answer); verification is retried.</summary>
    VerificationFailed,

    RefundPending,

    PartiallyRefunded,

    Refunded,

    /// <summary>The provider's facts do not match ours (amount, currency, reference, or money after a failure): a person decides.</summary>
    ReconciliationRequired,
}

/// <summary>What a single attempt to pay did (one per trip to the provider).</summary>
public enum PaymentAttemptStatus
{
    Started,
    Succeeded,
    Failed,
}

/// <summary>What became of a received provider callback.</summary>
public enum CallbackProcessingStatus
{
    Received,
    Processed,

    /// <summary>Already seen (same payload or same provider event): ignored, no effect.</summary>
    Duplicate,

    /// <summary>Not authentic, or about an unknown payment: ignored.</summary>
    Rejected,

    /// <summary>Processing threw; it can be retried.</summary>
    Failed,
}

/// <summary>What the booking should do because of a payment change (applied by the payment handler, Phase 6.3).</summary>
public enum BookingAction
{
    None,

    /// <summary>The full amount is verified: confirm the booking.</summary>
    Confirm,

    /// <summary>The money does not add up: put the booking under payment review.</summary>
    Review,
}

/// <summary>
/// The payment lifecycle. Final: Refunded. Failed and Cancelled only move to reconciliation, when the
/// provider later reports that money did arrive.
/// <list type="bullet">
/// <item>Initiated → Pending, Succeeded, Failed, Cancelled, VerificationFailed, ReconciliationRequired.</item>
/// <item>Pending → Succeeded, Failed, Cancelled, VerificationFailed, ReconciliationRequired.</item>
/// <item>VerificationFailed → Pending, Succeeded, Failed, Cancelled, ReconciliationRequired (verification retried).</item>
/// <item>Succeeded → RefundPending, ReconciliationRequired.</item>
/// <item>RefundPending → Succeeded, PartiallyRefunded or ReconciliationRequired (refund failed: back to where it was), PartiallyRefunded, Refunded.</item>
/// <item>PartiallyRefunded → RefundPending.</item>
/// <item>ReconciliationRequired → Succeeded, Failed, RefundPending (resolved by a person).</item>
/// </list>
/// </summary>
public static class PaymentStatusRules
{
    private static readonly Dictionary<PaymentStatus, PaymentStatus[]> Allowed = new()
    {
        [PaymentStatus.Initiated] =
        [
            PaymentStatus.Pending, PaymentStatus.Succeeded, PaymentStatus.Failed, PaymentStatus.Cancelled,
            PaymentStatus.VerificationFailed, PaymentStatus.ReconciliationRequired,
        ],
        [PaymentStatus.Pending] =
        [
            PaymentStatus.Succeeded, PaymentStatus.Failed, PaymentStatus.Cancelled, PaymentStatus.VerificationFailed,
            PaymentStatus.ReconciliationRequired,
        ],
        [PaymentStatus.VerificationFailed] =
        [
            PaymentStatus.Pending, PaymentStatus.Succeeded, PaymentStatus.Failed, PaymentStatus.Cancelled,
            PaymentStatus.ReconciliationRequired,
        ],
        [PaymentStatus.Succeeded] = [PaymentStatus.RefundPending, PaymentStatus.ReconciliationRequired],
        [PaymentStatus.RefundPending] =
            [PaymentStatus.Succeeded, PaymentStatus.PartiallyRefunded, PaymentStatus.Refunded, PaymentStatus.ReconciliationRequired],
        [PaymentStatus.PartiallyRefunded] = [PaymentStatus.RefundPending],
        [PaymentStatus.ReconciliationRequired] = [PaymentStatus.Succeeded, PaymentStatus.Failed, PaymentStatus.RefundPending],
        [PaymentStatus.Failed] = [PaymentStatus.ReconciliationRequired],
        [PaymentStatus.Cancelled] = [PaymentStatus.ReconciliationRequired],
        [PaymentStatus.Refunded] = [],
    };

    public static bool CanMove(PaymentStatus from, PaymentStatus to) =>
        Allowed.TryGetValue(from, out var targets) && targets.Contains(to);

    public static IReadOnlyList<PaymentStatus> NextStatuses(PaymentStatus from) =>
        Allowed.TryGetValue(from, out var targets) ? targets : [];

    public static bool IsFinal(PaymentStatus status) => NextStatuses(status).Count == 0;

    /// <summary>Still waiting for the payer or the provider: a booking has at most one such payment.</summary>
    public static bool IsOpen(PaymentStatus status) =>
        status is PaymentStatus.Initiated or PaymentStatus.Pending or PaymentStatus.VerificationFailed;

    /// <summary>The statuses in which money was received, for queries.</summary>
    public static readonly PaymentStatus[] MoneyReceivedStatuses =
        [PaymentStatus.Succeeded, PaymentStatus.RefundPending, PaymentStatus.PartiallyRefunded, PaymentStatus.Refunded];

    /// <summary>Money was received (even if some or all of it has since been refunded).</summary>
    public static bool MoneyReceived(PaymentStatus status) =>
        status is PaymentStatus.Succeeded or PaymentStatus.RefundPending or PaymentStatus.PartiallyRefunded or PaymentStatus.Refunded;
}
