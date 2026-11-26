using EventFlow.Domain.Inventory;

namespace EventFlow.Application.Inventory;

/// <summary>
/// Moves an event's inventory counters for a booking, all or nothing (PRD §8.3, FR-BKG). Every
/// counter the booking uses (event, ticket types, slots; see <see cref="CapacityCalculator"/>) is
/// changed by one conditional atomic UPDATE inside one database transaction, with a ledger row per
/// change. If any counter cannot move, nothing moves.
/// <para>
/// Capacity only: whether the event, ticket or slot is open for booking, sale windows and per-user
/// limits are the booking service's job (Phase 5). Not organizer-facing, so there is no event-access
/// check. If the caller already has a transaction open (e.g. to save the booking too), this joins it.
/// </para>
/// </summary>
public interface IInventoryReservationService
{
    /// <summary>
    /// Holds places for a booking. Throws 400 VALIDATION_FAILED if the lines do not fit the event,
    /// 409 EVENT_CAPACITY_EXCEEDED / TICKET_SOLD_OUT / SLOT_SOLD_OUT if there is not enough room
    /// (also when another booking took the last places a moment earlier), 404 if the event is unknown.
    /// Returns what was taken from each counter.
    /// </summary>
    Task<IReadOnlyList<InventoryDemand>> ReserveAsync(
        Guid eventId, IReadOnlyList<CapacityLine> lines, Guid? bookingId, string? referenceId, CancellationToken cancellationToken);

    /// <summary>Moves a booking's held places to confirmed (payment succeeded, or a free booking).</summary>
    Task ConfirmAsync(
        Guid eventId, IReadOnlyList<CapacityLine> lines, Guid? bookingId, string? referenceId, CancellationToken cancellationToken);

    /// <summary>Gives back a booking's held places (expired, abandoned, payment failed).</summary>
    Task ReleaseReservationAsync(
        Guid eventId, IReadOnlyList<CapacityLine> lines, Guid? bookingId, string? referenceId, CancellationToken cancellationToken);

    /// <summary>Puts a cancelled booking's confirmed places back on sale.</summary>
    Task ReleaseConfirmedAsync(
        Guid eventId, IReadOnlyList<CapacityLine> lines, Guid? bookingId, string? referenceId, CancellationToken cancellationToken);
}
