using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common;
using EventFlow.Domain.Common.Errors;

namespace EventFlow.Domain.Inventory;

/// <summary>Whether a ticket type can be bought and seen (FR-TKT-07, FR-TKT-11).</summary>
public enum TicketStatus
{
    /// <summary>On sale (within its sale window).</summary>
    Active,

    /// <summary>Shown but not purchasable for now, e.g. sales paused by the organizer.</summary>
    Paused,

    /// <summary>Not shown publicly (e.g. invitation-only tickets, later with access codes).</summary>
    Hidden,

    /// <summary>Retired. Kept for bookings that refer to it, never sold again unless reactivated.</summary>
    Inactive,
}

/// <summary>
/// A kind of ticket for an event, e.g. "Early Bird — NPR 500, 50 available" (PRD §5.2, §12.3).
/// Availability counters arrive in Phase 3.3.
/// </summary>
public sealed class TicketType : AuditableEntity, IConcurrencyStamped
{
    public const int NameMinLength = 2;
    public const int NameMaxLength = 80;
    public const int DescriptionMaxLength = 500;
    public const int MaxQuantity = InventoryValidation.MaxQuantity;

    private TicketType()
    {
        // for EF Core
    }

    public Guid EventId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    /// <summary>0 for free tickets.</summary>
    public decimal Price { get; private set; }

    /// <summary>ISO 4217, e.g. "NPR". The same for every ticket of an event.</summary>
    public string CurrencyCode { get; private set; } = string.Empty;

    /// <summary>How many of this ticket can be sold in total.</summary>
    public int AllocatedQuantity { get; private set; }

    public int MinPerOrder { get; private set; }

    public int MaxPerOrder { get; private set; }

    /// <summary>Null: follows the event's booking window.</summary>
    public DateTimeOffset? SalesStartAtUtc { get; private set; }

    public DateTimeOffset? SalesEndAtUtc { get; private set; }

    public TicketStatus Status { get; private set; }

    /// <summary>Given away rather than sold, e.g. speaker or press passes (FR-TKT-09).</summary>
    public bool IsComplimentary { get; private set; }

    public int SortOrder { get; private set; }

    public Guid ConcurrencyStamp { get; private set; } = Guid.NewGuid();

    public void RenewConcurrencyStamp() => ConcurrencyStamp = Guid.NewGuid();

    /// <summary>
    /// Places held by unpaid or in-progress bookings. Changed only by atomic SQL updates in the
    /// inventory reservation service (Phase 3.7), never by editing the ticket type, so bookings do not
    /// change its version.
    /// </summary>
    public int ReservedQuantity { get; private set; }

    /// <summary>Places taken by confirmed bookings (see <see cref="ReservedQuantity"/>).</summary>
    public int ConfirmedQuantity { get; private set; }

    public InventoryCounts Counts => new(AllocatedQuantity, ReservedQuantity, ConfirmedQuantity);

    public bool IsFree => Price == 0m;

    /// <summary>Creates a ticket type for <paramref name="evt"/>. Throws DomainException listing invalid fields.</summary>
    public static TicketType Create(Event evt, TicketDetails details, InventoryRules rules, int sortOrder)
    {
        ArgumentNullException.ThrowIfNull(evt);
        var ticket = new TicketType { EventId = evt.Id, SortOrder = sortOrder };
        ticket.Apply(evt, details, rules, isNew: true);
        return ticket;
    }

    public void Update(Event evt, TicketDetails details, InventoryRules rules)
    {
        ArgumentNullException.ThrowIfNull(evt);
        if (evt.Id != EventId)
        {
            throw new InvalidOperationException("A ticket belongs to exactly one event.");
        }
        Apply(evt, details, rules, isNew: false);
    }

    private void Apply(Event evt, TicketDetails d, InventoryRules rules, bool isNew)
    {
        ArgumentNullException.ThrowIfNull(d);
        ArgumentNullException.ThrowIfNull(rules);

        InventoryValidation.EnsureEventEditable(evt, "Tickets");
        if (evt.BookingModel == BookingModel.SlotsOnly)
        {
            throw new DomainException(
                ErrorCodes.TicketsNotUsed, "This event is booked by time slot only. Change its booking model to add tickets.", ErrorType.BusinessRule);
        }

        var errors = new Dictionary<string, string[]>();
        void Fail(string field, string message) => errors.TryAdd(field, [message]);

        var name = InventoryValidation.Text(d.Name, NameMinLength, NameMaxLength, "name", "Name", Fail, required: true);
        var description = InventoryValidation.Text(d.Description, 0, DescriptionMaxLength, "description", "Description", Fail, required: false);
        var currency = InventoryValidation.Money(d.Price, d.CurrencyCode, rules, Fail);

        if (d.IsComplimentary && d.Price is > 0)
        {
            Fail("price", "Complimentary tickets are free: set the price to 0.");
        }

        if (d.AllocatedQuantity is null or < 1 or > MaxQuantity)
        {
            Fail("allocatedQuantity", $"Quantity must be between 1 and {MaxQuantity}.");
        }
        var (min, max) = InventoryValidation.PerOrder(d.MinPerOrder, d.MaxPerOrder, d.AllocatedQuantity, "quantity available", Fail);

        if (d.Status is null || !Enum.IsDefined(d.Status.Value))
        {
            Fail("status", "Choose a status: Active, Paused, Hidden or Inactive.");
        }

        var (salesStart, salesEnd) = InventoryValidation.SalesWindow(
            d.SalesStartAtLocal, d.SalesEndAtLocal, evt, evt.EndsAtUtc, "the event ends", Fail);

        if (!isNew && evt.HasBeenPublished && currency is not null && currency != CurrencyCode)
        {
            Fail("currencyCode", "The currency cannot change after the event has been published.");
        }

        if (errors.Count > 0)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The ticket has invalid fields.", ErrorType.Validation, errors);
        }

        // Only reachable once bookings exist; the database's no-oversell check backs this up for races.
        InventoryCapacity.EnsureCoversHeld(d.AllocatedQuantity, Counts, "allocatedQuantity", "this ticket");

        Name = name!;
        Description = description;
        CurrencyCode = currency!;
        Price = d.Price!.Value;
        AllocatedQuantity = d.AllocatedQuantity!.Value;
        MinPerOrder = min;
        MaxPerOrder = max;
        SalesStartAtUtc = salesStart;
        SalesEndAtUtc = salesEnd;
        Status = d.Status!.Value;
        IsComplimentary = d.IsComplimentary;
    }
}

/// <summary>Ticket fields as entered; sale times are local wall-clock times in the event's zone.</summary>
public sealed record TicketDetails(
    string? Name,
    string? Description,
    decimal? Price,
    string? CurrencyCode,
    int? AllocatedQuantity,
    int? MinPerOrder,
    int? MaxPerOrder,
    DateTime? SalesStartAtLocal,
    DateTime? SalesEndAtLocal,
    TicketStatus? Status,
    bool IsComplimentary);
