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
    public const decimal MaxPrice = 10_000_000m;
    public const int MaxQuantity = 100_000;
    public const int MaxPerOrderLimit = 100;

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

    public bool IsFree => Price == 0m;

    /// <summary>Creates a ticket type for <paramref name="evt"/>. Throws DomainException listing invalid fields.</summary>
    public static TicketType Create(Event evt, TicketDetails details, TicketRules rules, int sortOrder)
    {
        ArgumentNullException.ThrowIfNull(evt);
        var ticket = new TicketType { EventId = evt.Id, SortOrder = sortOrder };
        ticket.Apply(evt, details, rules, isNew: true);
        return ticket;
    }

    public void Update(Event evt, TicketDetails details, TicketRules rules)
    {
        ArgumentNullException.ThrowIfNull(evt);
        if (evt.Id != EventId)
        {
            throw new InvalidOperationException("A ticket belongs to exactly one event.");
        }
        Apply(evt, details, rules, isNew: false);
    }

    private void Apply(Event evt, TicketDetails d, TicketRules rules, bool isNew)
    {
        ArgumentNullException.ThrowIfNull(d);
        ArgumentNullException.ThrowIfNull(rules);

        if (EventStatusRules.IsFinal(evt.Status))
        {
            throw new DomainException(
                ErrorCodes.EventNotEditable, $"Tickets of a {evt.Status.ToString().ToLowerInvariant()} event cannot be changed.", ErrorType.BusinessRule);
        }
        if (evt.BookingModel == BookingModel.SlotsOnly)
        {
            throw new DomainException(
                ErrorCodes.TicketsNotUsed, "This event is booked by time slot only. Change its booking model to add tickets.", ErrorType.BusinessRule);
        }

        var errors = new Dictionary<string, string[]>();
        void Fail(string field, string message) => errors.TryAdd(field, [message]);

        var name = d.Name?.Trim() ?? string.Empty;
        if (name.Length is < NameMinLength or > NameMaxLength)
        {
            Fail("name", $"Name must be {NameMinLength}-{NameMaxLength} characters.");
        }

        var description = string.IsNullOrWhiteSpace(d.Description) ? null : d.Description.Trim();
        if (description?.Length > DescriptionMaxLength)
        {
            Fail("description", $"Description must be at most {DescriptionMaxLength} characters.");
        }

        // ---- Money ----------------------------------------------------------------------------
        var currency = d.CurrencyCode?.Trim().ToUpperInvariant();
        if (currency is null || !Currencies.IsKnown(currency) || !rules.EnabledCurrencies.Contains(currency))
        {
            Fail("currencyCode", $"Choose a supported currency: {string.Join(", ", rules.EnabledCurrencies)}.");
        }
        else if (rules.EventCurrency is { } eventCurrency && eventCurrency != currency)
        {
            Fail("currencyCode", $"All tickets of an event use one currency ({eventCurrency}).");
        }

        if (d.Price is null or < 0 or > MaxPrice)
        {
            Fail("price", $"Price must be between 0 (free) and {MaxPrice:N0}.");
        }
        else if (currency is not null && Currencies.IsKnown(currency) && !Currencies.FitsMinorUnits(d.Price.Value, currency))
        {
            Fail("price", $"{currency} prices can have at most {Currencies.DecimalsOf(currency)} decimal places.");
        }

        if (d.IsComplimentary && d.Price is > 0)
        {
            Fail("price", "Complimentary tickets are free: set the price to 0.");
        }

        // ---- Quantities ---------------------------------------------------------------------
        if (d.AllocatedQuantity is null or < 1 or > MaxQuantity)
        {
            Fail("allocatedQuantity", $"Quantity must be between 1 and {MaxQuantity}.");
        }

        var min = d.MinPerOrder ?? 1;
        var max = d.MaxPerOrder ?? Math.Min(10, d.AllocatedQuantity ?? 10);
        if (min < 1 || min > MaxPerOrderLimit)
        {
            Fail("minPerOrder", $"Minimum per order must be between 1 and {MaxPerOrderLimit}.");
        }
        if (max < min || max > MaxPerOrderLimit)
        {
            Fail("maxPerOrder", $"Maximum per order must be between the minimum and {MaxPerOrderLimit}.");
        }
        else if (d.AllocatedQuantity is { } allocated and >= 1 && max > allocated)
        {
            Fail("maxPerOrder", "Maximum per order cannot exceed the quantity available.");
        }

        if (d.Status is null || !Enum.IsDefined(d.Status.Value))
        {
            Fail("status", "Choose a status: Active, Paused, Hidden or Inactive.");
        }

        // ---- Sale window (local times in the event's zone) -------------------------------------
        var zone = EventTime.FindZone(evt.TimeZoneId) ?? TimeZoneInfo.Utc;
        DateTimeOffset? Convert(DateTime? local, string field)
        {
            if (local is null)
            {
                return null;
            }
            var (utc, error) = EventTime.ToUtc(local.Value, zone);
            if (error is not null)
            {
                Fail(field, error);
            }
            return utc;
        }

        var salesStart = Convert(d.SalesStartAtLocal, "salesStartAtLocal");
        var salesEnd = Convert(d.SalesEndAtLocal, "salesEndAtLocal");
        if (salesStart is { } s && salesEnd is { } e && s >= e)
        {
            Fail("salesEndAtLocal", "Sales must end after they start.");
        }
        if (salesEnd is { } end && end > evt.EndsAtUtc)
        {
            Fail("salesEndAtLocal", "Sales cannot continue after the event ends.");
        }
        if (salesStart is { } start && start >= evt.EndsAtUtc)
        {
            Fail("salesStartAtLocal", "Sales must start before the event ends.");
        }

        // ---- Rules that apply once the event has been public -----------------------------------
        if (!isNew && evt.HasBeenPublished && currency is not null && currency != CurrencyCode)
        {
            Fail("currencyCode", "The currency cannot change after the event has been published.");
        }

        if (errors.Count > 0)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The ticket has invalid fields.", ErrorType.Validation, errors);
        }

        Name = name;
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

/// <param name="EnabledCurrencies">Currencies the platform currently accepts (configuration).</param>
/// <param name="EventCurrency">The currency the event's other tickets already use, if any.</param>
public sealed record TicketRules(IReadOnlyCollection<string> EnabledCurrencies, string? EventCurrency);
