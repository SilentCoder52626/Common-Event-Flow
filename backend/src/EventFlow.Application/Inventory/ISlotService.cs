using EventFlow.Application.Catalog;
using EventFlow.Domain.Inventory;

namespace EventFlow.Application.Inventory;

/// <summary>
/// Time slots / sessions of an event (FR-SLT-01..06, 10). Every method checks event access first
/// (ManageInventory for changes, View for reading).
/// </summary>
public interface ISlotService
{
    Task<IReadOnlyList<SlotView>> ListAsync(Guid organizerUserId, Guid eventId, CancellationToken cancellationToken);

    Task<SlotView> CreateAsync(Guid organizerUserId, Guid eventId, SlotDetails details, CancellationToken cancellationToken);

    /// <summary>Replaces the slot's settings; <paramref name="version"/> must match (STALE_VERSION otherwise).</summary>
    Task<SlotView> UpdateAsync(
        Guid organizerUserId, Guid eventId, Guid slotId, SlotDetails details, string? version, CancellationToken cancellationToken);

    /// <summary>Stops new bookings for the slot (it can be reopened by setting status Open).</summary>
    Task<SlotView> CloseAsync(Guid organizerUserId, Guid eventId, Guid slotId, CancellationToken cancellationToken);

    /// <summary>Cancels the slot for good, with a reason attendees will see.</summary>
    Task<SlotView> CancelAsync(Guid organizerUserId, Guid eventId, Guid slotId, string? reason, CancellationToken cancellationToken);

    /// <summary>Deletes a slot of a never-published event; afterwards SLOT_IN_USE (409): close or cancel it instead.</summary>
    Task DeleteAsync(Guid organizerUserId, Guid eventId, Guid slotId, CancellationToken cancellationToken);
}

public sealed record SlotView(
    Guid Id,
    string Name,
    string? Description,
    string? Room,
    string? HostName,
    EventInstant StartsAt,
    EventInstant EndsAt,
    int Capacity,
    decimal? Price,
    string? CurrencyCode,
    int MinPerOrder,
    int MaxPerOrder,
    EventInstant? SalesStartAt,
    EventInstant? SalesEndAt,
    SlotStatus Status,
    string? CancellationReason,
    InventoryCountsView Inventory,
    string Version);
