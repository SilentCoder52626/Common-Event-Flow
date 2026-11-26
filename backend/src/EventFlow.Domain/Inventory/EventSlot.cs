using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common;
using EventFlow.Domain.Common.Errors;

namespace EventFlow.Domain.Inventory;

/// <summary>Whether a slot takes bookings (FR-SLT-06, FR-SLT-10).</summary>
public enum SlotStatus
{
    /// <summary>Bookable (within its booking window, while places remain).</summary>
    Open,

    /// <summary>No new bookings; existing ones stay valid. Can be reopened.</summary>
    Closed,

    /// <summary>Will not take place. Final; attendees are notified (Phase 8).</summary>
    Cancelled,
}

/// <summary>
/// A bookable time slot or session of an event, e.g. "Workshop A, 10:00-12:00, 25 places"
/// (PRD §5.3, §12.3). Availability counters arrive in Phase 3.3.
/// </summary>
public sealed class EventSlot : AuditableEntity, IConcurrencyStamped
{
    public const int NameMinLength = 2;
    public const int NameMaxLength = 80;
    public const int DescriptionMaxLength = 500;
    public const int PlaceMaxLength = 120;
    public const int CancellationReasonMinLength = 10;
    public const int CancellationReasonMaxLength = 500;

    private EventSlot()
    {
        // for EF Core
    }

    public Guid EventId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    /// <summary>Room or place within the venue, e.g. "Hall B".</summary>
    public string? Room { get; private set; }

    /// <summary>Who runs the session, e.g. a trainer or doctor.</summary>
    public string? HostName { get; private set; }

    public DateTimeOffset StartsAtUtc { get; private set; }

    public DateTimeOffset EndsAtUtc { get; private set; }

    public int Capacity { get; private set; }

    /// <summary>
    /// Slot-only events: the slot's own price (0 = free). Ticket-and-slot events: null, because
    /// the chosen ticket sets the price (FR-SLT-03).
    /// </summary>
    public decimal? Price { get; private set; }

    public string? CurrencyCode { get; private set; }

    public int MinPerOrder { get; private set; }

    public int MaxPerOrder { get; private set; }

    /// <summary>Null: follows the event's booking window.</summary>
    public DateTimeOffset? SalesStartAtUtc { get; private set; }

    /// <summary>Null: bookable until the slot starts.</summary>
    public DateTimeOffset? SalesEndAtUtc { get; private set; }

    public SlotStatus Status { get; private set; }

    public DateTimeOffset? CancelledAtUtc { get; private set; }

    public string? CancellationReason { get; private set; }

    public Guid ConcurrencyStamp { get; private set; } = Guid.NewGuid();

    public void RenewConcurrencyStamp() => ConcurrencyStamp = Guid.NewGuid();

    /// <summary>
    /// Places held by unpaid or in-progress bookings. Changed only by atomic SQL updates in the
    /// inventory reservation service (Phase 3.7), never by editing the slot, so bookings do not
    /// change its version.
    /// </summary>
    public int ReservedQuantity { get; private set; }

    /// <summary>Places taken by confirmed bookings (see <see cref="ReservedQuantity"/>).</summary>
    public int ConfirmedQuantity { get; private set; }

    public InventoryCounts Counts => new(Capacity, ReservedQuantity, ConfirmedQuantity);

    public static EventSlot Create(Event evt, SlotDetails details, InventoryRules rules)
    {
        ArgumentNullException.ThrowIfNull(evt);
        var slot = new EventSlot { EventId = evt.Id };
        slot.Apply(evt, details, rules, isNew: true);
        return slot;
    }

    public void Update(Event evt, SlotDetails details, InventoryRules rules)
    {
        ArgumentNullException.ThrowIfNull(evt);
        if (evt.Id != EventId)
        {
            throw new InvalidOperationException("A slot belongs to exactly one event.");
        }
        EnsureNotCancelled();
        Apply(evt, details, rules, isNew: false);
    }

    /// <summary>Stops new bookings; existing bookings stay valid.</summary>
    public void Close(Event evt)
    {
        InventoryValidation.EnsureEventEditable(evt, "Slots");
        EnsureNotCancelled();
        if (Status == SlotStatus.Closed)
        {
            throw new DomainException(ErrorCodes.InvalidStatusTransition, "This slot is already closed.", ErrorType.Conflict);
        }
        Status = SlotStatus.Closed;
    }

    /// <summary>Cancels the slot for good, with a reason attendees will see (FR-SLT-10).</summary>
    public void Cancel(Event evt, string? reason, DateTimeOffset now)
    {
        InventoryValidation.EnsureEventEditable(evt, "Slots");
        EnsureNotCancelled();

        var clean = reason?.Trim();
        if (clean is null || clean.Length is < CancellationReasonMinLength or > CancellationReasonMaxLength)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "Explain why the slot is cancelled.", ErrorType.Validation,
                new Dictionary<string, string[]>
                {
                    ["reason"] = [$"Give a reason of {CancellationReasonMinLength}-{CancellationReasonMaxLength} characters; attendees will see it."],
                });
        }

        Status = SlotStatus.Cancelled;
        CancelledAtUtc = now;
        CancellationReason = clean;
    }

    private void EnsureNotCancelled()
    {
        if (Status == SlotStatus.Cancelled)
        {
            throw new DomainException(ErrorCodes.InvalidStatusTransition, "A cancelled slot cannot be changed.", ErrorType.Conflict);
        }
    }

    private void Apply(Event evt, SlotDetails d, InventoryRules rules, bool isNew)
    {
        ArgumentNullException.ThrowIfNull(d);
        ArgumentNullException.ThrowIfNull(rules);

        InventoryValidation.EnsureEventEditable(evt, "Slots");
        if (evt.BookingModel == BookingModel.TicketsOnly)
        {
            throw new DomainException(
                ErrorCodes.SlotsNotUsed, "This event is booked by ticket only. Change its booking model to add time slots.", ErrorType.BusinessRule);
        }

        var errors = new Dictionary<string, string[]>();
        void Fail(string field, string message) => errors.TryAdd(field, [message]);

        var name = InventoryValidation.Text(d.Name, NameMinLength, NameMaxLength, "name", "Name", Fail, required: true);
        var description = InventoryValidation.Text(d.Description, 0, DescriptionMaxLength, "description", "Description", Fail, required: false);
        var room = InventoryValidation.Text(d.Room, 0, PlaceMaxLength, "room", "Room", Fail, required: false);
        var host = InventoryValidation.Text(d.HostName, 0, PlaceMaxLength, "hostName", "Host", Fail, required: false);

        // ---- Time: a slot happens within the event --------------------------------------------
        var starts = InventoryValidation.LocalToUtc(d.StartsAtLocal, evt, "startsAtLocal", Fail);
        var ends = InventoryValidation.LocalToUtc(d.EndsAtLocal, evt, "endsAtLocal", Fail);
        if (d.StartsAtLocal is null)
        {
            Fail("startsAtLocal", "This date and time is required.");
        }
        if (d.EndsAtLocal is null)
        {
            Fail("endsAtLocal", "This date and time is required.");
        }
        if (starts is { } s && ends is { } e)
        {
            if (e <= s)
            {
                Fail("endsAtLocal", "The slot must end after it starts.");
            }
            if (s < evt.StartsAtUtc || e > evt.EndsAtUtc)
            {
                Fail("startsAtLocal", "The slot must take place within the event's start and end times.");
            }
        }

        if (d.Capacity is null or < 1 or > InventoryValidation.MaxQuantity)
        {
            Fail("capacity", $"Capacity must be between 1 and {InventoryValidation.MaxQuantity}.");
        }
        var (min, max) = InventoryValidation.PerOrder(d.MinPerOrder, d.MaxPerOrder, d.Capacity, "slot capacity", Fail);

        // ---- Price: own price for slot-only events, none when tickets set the price ------------
        string? currency = null;
        if (evt.BookingModel == BookingModel.SlotsOnly)
        {
            currency = InventoryValidation.Money(d.Price, d.CurrencyCode, rules, Fail);
            if (!isNew && evt.HasBeenPublished && currency is not null && CurrencyCode is not null && currency != CurrencyCode)
            {
                Fail("currencyCode", "The currency cannot change after the event has been published.");
            }
        }
        else if (d.Price is not null || !string.IsNullOrWhiteSpace(d.CurrencyCode))
        {
            Fail("price", "In events with tickets and slots, the ticket sets the price. Leave the slot's price empty.");
        }

        if (d.Status is null || d.Status == SlotStatus.Cancelled || !Enum.IsDefined(d.Status.Value))
        {
            Fail("status", "Choose Open or Closed. Use cancel to cancel a slot.");
        }

        var (salesStart, salesEnd) = InventoryValidation.SalesWindow(
            d.SalesStartAtLocal, d.SalesEndAtLocal, evt, ends ?? evt.EndsAtUtc, "the slot ends", Fail);

        if (errors.Count > 0)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The slot has invalid fields.", ErrorType.Validation, errors);
        }

        // Only reachable once bookings exist; the database's no-oversell check backs this up for races.
        InventoryCapacity.EnsureCoversHeld(d.Capacity, Counts, "capacity", "this time slot");

        Name = name!;
        Description = description;
        Room = room;
        HostName = host;
        StartsAtUtc = starts!.Value;
        EndsAtUtc = ends!.Value;
        Capacity = d.Capacity!.Value;
        Price = evt.BookingModel == BookingModel.SlotsOnly ? d.Price : null;
        CurrencyCode = currency;
        MinPerOrder = min;
        MaxPerOrder = max;
        SalesStartAtUtc = salesStart;
        SalesEndAtUtc = salesEnd;
        Status = d.Status!.Value;
    }
}

/// <summary>Slot fields as entered; times are local wall-clock times in the event's zone.</summary>
public sealed record SlotDetails(
    string? Name,
    string? Description,
    string? Room,
    string? HostName,
    DateTime? StartsAtLocal,
    DateTime? EndsAtLocal,
    int? Capacity,
    decimal? Price,
    string? CurrencyCode,
    int? MinPerOrder,
    int? MaxPerOrder,
    DateTime? SalesStartAtLocal,
    DateTime? SalesEndAtLocal,
    SlotStatus? Status);
