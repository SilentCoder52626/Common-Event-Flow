namespace EventFlow.Domain.Bookings;

/// <summary>
/// Where a booking is in its life (PRD §7.2, FR-BKG-12). Payment progress and refunds are tracked
/// by the payment (Phase 6), not here: a booking can be Confirmed while a refund is pending.
/// "Reserved" in the PRD is <see cref="PendingPayment"/>: an unpaid booking always holds its places.
/// </summary>
public enum BookingStatus
{
    /// <summary>Places are held until <c>ExpiresAtUtc</c> while payment is completed.</summary>
    PendingPayment,

    /// <summary>Valid: free, or paid and verified.</summary>
    Confirmed,

    /// <summary>Cancelled by the attendee, the organizer, an administrator or the system.</summary>
    Cancelled,

    /// <summary>Not paid in time; its places went back on sale. A late payment can still revive it.</summary>
    Expired,

    /// <summary>The payment outcome needs reconciliation before the booking can be settled.</summary>
    PaymentReview,
}

/// <summary>Which places this booking currently takes from inventory.</summary>
public enum InventoryHold
{
    None,
    Reserved,
    Confirmed,
}

/// <summary>
/// What the inventory service must do for a status change, all or nothing with the booking save
/// (the counters themselves are changed by <c>IInventoryReservationService</c>).
/// </summary>
public enum InventoryEffect
{
    None,

    /// <summary>Hold new places (paid booking created).</summary>
    Reserve,

    /// <summary>Take places straight to confirmed: a free booking, or a late payment whose places were released.</summary>
    ReserveAndConfirm,

    /// <summary>Held places become confirmed (payment verified).</summary>
    ConfirmReserved,

    /// <summary>Held places go back on sale (expired, abandoned or cancelled before payment).</summary>
    ReleaseReserved,

    /// <summary>Confirmed places go back on sale (cancelled, when the policy releases them).</summary>
    ReleaseConfirmed,
}

/// <summary>Who changed a booking.</summary>
public enum BookingActor
{
    Attendee,
    Organizer,
    Administrator,

    /// <summary>Background work or an event-wide action, e.g. expiry or event cancellation.</summary>
    System,
}

/// <summary>
/// The booking lifecycle. A paid booking starts PendingPayment, a free one Confirmed.
/// <list type="bullet">
/// <item>PendingPayment → Confirmed (payment verified), Expired (not paid in time), Cancelled
/// (abandoned or cancelled), PaymentReview (payment problem).</item>
/// <item>Confirmed → Cancelled (by the attendee within the policy, the organizer, an administrator
/// or the system).</item>
/// <item>Expired → Confirmed (late payment, places still free) or PaymentReview (late payment,
/// places gone: refund or manual decision).</item>
/// <item>PaymentReview → Confirmed or Cancelled once resolved.</item>
/// <item>Cancelled is final.</item>
/// </list>
/// </summary>
public static class BookingStatusRules
{
    private static readonly Dictionary<BookingStatus, BookingStatus[]> Allowed = new()
    {
        [BookingStatus.PendingPayment] =
            [BookingStatus.Confirmed, BookingStatus.Cancelled, BookingStatus.Expired, BookingStatus.PaymentReview],
        [BookingStatus.Confirmed] = [BookingStatus.Cancelled],
        [BookingStatus.Expired] = [BookingStatus.Confirmed, BookingStatus.PaymentReview],
        [BookingStatus.PaymentReview] = [BookingStatus.Confirmed, BookingStatus.Cancelled],
        [BookingStatus.Cancelled] = [],
    };

    public static bool CanMove(BookingStatus from, BookingStatus to) =>
        Allowed.TryGetValue(from, out var targets) && targets.Contains(to);

    public static IReadOnlyList<BookingStatus> NextStatuses(BookingStatus from) =>
        Allowed.TryGetValue(from, out var targets) ? targets : [];

    public static bool IsFinal(BookingStatus status) => NextStatuses(status).Count == 0;

    /// <summary>
    /// The inventory work for a change. Places are confirmed or released according to what the
    /// booking holds, so a step can never release twice or confirm places it does not hold.
    /// </summary>
    public static InventoryEffect EffectOf(InventoryHold held, BookingStatus to, bool releaseConfirmedPlaces) =>
        (held, to) switch
        {
            (InventoryHold.Reserved, BookingStatus.Confirmed) => InventoryEffect.ConfirmReserved,
            (InventoryHold.None, BookingStatus.Confirmed) => InventoryEffect.ReserveAndConfirm,
            (InventoryHold.Reserved, BookingStatus.Expired or BookingStatus.Cancelled) => InventoryEffect.ReleaseReserved,
            (InventoryHold.Confirmed, BookingStatus.Cancelled) when releaseConfirmedPlaces => InventoryEffect.ReleaseConfirmed,
            _ => InventoryEffect.None,
        };

    /// <summary>What the booking holds after an effect is applied.</summary>
    public static InventoryHold HoldAfter(InventoryHold held, InventoryEffect effect) => effect switch
    {
        InventoryEffect.Reserve => InventoryHold.Reserved,
        InventoryEffect.ReserveAndConfirm or InventoryEffect.ConfirmReserved => InventoryHold.Confirmed,
        InventoryEffect.ReleaseReserved or InventoryEffect.ReleaseConfirmed => InventoryHold.None,
        _ => held,
    };
}
