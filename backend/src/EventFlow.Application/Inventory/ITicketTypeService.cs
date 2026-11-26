using EventFlow.Application.Catalog;
using EventFlow.Domain.Inventory;

namespace EventFlow.Application.Inventory;

/// <summary>
/// Ticket types of an event (FR-TKT-01..08, 11). Every method checks event access first
/// (ManageInventory for changes, View for reading).
/// </summary>
public interface ITicketTypeService
{
    Task<IReadOnlyList<TicketTypeView>> ListAsync(Guid organizerUserId, Guid eventId, CancellationToken cancellationToken);

    Task<TicketTypeView> CreateAsync(Guid organizerUserId, Guid eventId, TicketDetails details, CancellationToken cancellationToken);

    /// <summary>Replaces the ticket's settings; <paramref name="version"/> must match (STALE_VERSION otherwise).</summary>
    Task<TicketTypeView> UpdateAsync(
        Guid organizerUserId, Guid eventId, Guid ticketTypeId, TicketDetails details, string? version, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes a ticket of an event that has never been published. Afterwards bookings may refer to
    /// it: TICKET_IN_USE (409) asks to set it Inactive instead.
    /// </summary>
    Task DeleteAsync(Guid organizerUserId, Guid eventId, Guid ticketTypeId, CancellationToken cancellationToken);
}

public sealed record TicketTypeView(
    Guid Id,
    string Name,
    string? Description,
    decimal Price,
    string CurrencyCode,
    bool IsFree,
    bool IsComplimentary,
    int AllocatedQuantity,
    int MinPerOrder,
    int MaxPerOrder,
    EventInstant? SalesStartAt,
    EventInstant? SalesEndAt,
    TicketStatus Status,
    int SortOrder,
    InventoryCountsView Inventory,
    string Version);

/// <summary>Live counters: places held by unpaid bookings, confirmed, and still available (null: no limit).</summary>
public sealed record InventoryCountsView(int Reserved, int Confirmed, int? Available)
{
    public static InventoryCountsView From(InventoryCounts c) => new(c.Reserved, c.Confirmed, c.Available);
}

/// <summary>Currencies the platform accepts (PRD §10.7, open decision 3). Launch: NPR only.</summary>
public sealed class CurrencyOptions
{
    public const string SectionName = "Currencies";

    public const string LaunchCurrency = "NPR";

    /// <summary>
    /// Configured codes. Empty by default on purpose: the configuration binder appends to a
    /// pre-filled list, which would duplicate entries. Use <see cref="EffectiveCurrencies"/>.
    /// </summary>
    public List<string> Enabled { get; set; } = [];

    /// <summary>The enabled currencies, upper-cased and de-duplicated; NPR when none are configured.</summary>
    public IReadOnlyList<string> EffectiveCurrencies() => Enabled.Count == 0
        ? [LaunchCurrency]
        : Enabled.Select(c => c.Trim().ToUpperInvariant()).Where(c => c.Length > 0).Distinct().ToList();
}
