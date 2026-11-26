using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common;
using EventFlow.Domain.Common.Errors;

namespace EventFlow.Domain.Inventory;

/// <param name="EnabledCurrencies">Currencies the platform currently accepts (configuration).</param>
/// <param name="EventCurrency">The currency the event's other tickets and slots already use, if any.</param>
public sealed record InventoryRules(IReadOnlyCollection<string> EnabledCurrencies, string? EventCurrency);

/// <summary>
/// Validation shared by ticket types and slots, so money, per-order limits and sale windows follow
/// exactly the same rules for both. Each helper reports problems through <c>fail(field, message)</c>.
/// </summary>
internal static class InventoryValidation
{
    public const decimal MaxPrice = 10_000_000m;
    public const int MaxQuantity = 100_000;
    public const int MaxPerOrderLimit = 100;

    public static void EnsureEventEditable(Event evt, string what)
    {
        if (EventStatusRules.IsFinal(evt.Status))
        {
            throw new DomainException(
                ErrorCodes.EventNotEditable, $"{what} of a {evt.Status.ToString().ToLowerInvariant()} event cannot be changed.",
                ErrorType.BusinessRule);
        }
    }

    public static string? Text(string? value, int min, int max, string field, string label, Action<string, string> fail, bool required)
    {
        var clean = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        if (clean is null)
        {
            if (required)
            {
                fail(field, $"{label} must be {min}-{max} characters.");
            }
        }
        else if (clean.Length < min || clean.Length > max)
        {
            fail(field, $"{label} must be {min}-{max} characters.");
        }
        return clean;
    }

    /// <summary>Validates price and currency together; returns the normalized currency code.</summary>
    public static string? Money(
        decimal? price, string? currencyCode, InventoryRules rules, Action<string, string> fail, bool priceRequired = true)
    {
        var currency = currencyCode?.Trim().ToUpperInvariant();
        if (currency is null || !Currencies.IsKnown(currency) || !rules.EnabledCurrencies.Contains(currency))
        {
            fail("currencyCode", $"Choose a supported currency: {string.Join(", ", rules.EnabledCurrencies)}.");
        }
        else if (rules.EventCurrency is { } eventCurrency && eventCurrency != currency)
        {
            fail("currencyCode", $"All tickets and slots of an event use one currency ({eventCurrency}).");
        }

        if (price is null)
        {
            if (priceRequired)
            {
                fail("price", $"Price must be between 0 (free) and {MaxPrice:N0}.");
            }
        }
        else if (price is < 0 or > MaxPrice)
        {
            fail("price", $"Price must be between 0 (free) and {MaxPrice:N0}.");
        }
        else if (currency is not null && Currencies.IsKnown(currency) && !Currencies.FitsMinorUnits(price.Value, currency))
        {
            fail("price", $"{currency} prices can have at most {Currencies.DecimalsOf(currency)} decimal places.");
        }

        return currency;
    }

    public static (int Min, int Max) PerOrder(int? minInput, int? maxInput, int? quantity, string quantityLabel, Action<string, string> fail)
    {
        var min = minInput ?? 1;
        var max = maxInput ?? Math.Min(10, quantity is > 0 ? quantity.Value : 10);
        if (min < 1 || min > MaxPerOrderLimit)
        {
            fail("minPerOrder", $"Minimum per order must be between 1 and {MaxPerOrderLimit}.");
        }
        if (max < min || max > MaxPerOrderLimit)
        {
            fail("maxPerOrder", $"Maximum per order must be between the minimum and {MaxPerOrderLimit}.");
        }
        else if (quantity is >= 1 && max > quantity)
        {
            fail("maxPerOrder", $"Maximum per order cannot exceed the {quantityLabel}.");
        }
        return (min, max);
    }

    /// <summary>Converts an optional local time in the event's zone to UTC, reporting conversion errors.</summary>
    public static DateTimeOffset? LocalToUtc(DateTime? local, Event evt, string field, Action<string, string> fail)
    {
        if (local is null)
        {
            return null;
        }
        var zone = EventTime.FindZone(evt.TimeZoneId) ?? TimeZoneInfo.Utc;
        var (utc, error) = EventTime.ToUtc(local.Value, zone);
        if (error is not null)
        {
            fail(field, error);
        }
        return utc;
    }

    /// <summary>A sale/booking window must be ordered and must not run past <paramref name="latestEnd"/>.</summary>
    public static (DateTimeOffset? Start, DateTimeOffset? End) SalesWindow(
        DateTime? startLocal, DateTime? endLocal, Event evt, DateTimeOffset latestEnd, string whenLatest, Action<string, string> fail)
    {
        var start = LocalToUtc(startLocal, evt, "salesStartAtLocal", fail);
        var end = LocalToUtc(endLocal, evt, "salesEndAtLocal", fail);
        if (start is { } s && end is { } e && s >= e)
        {
            fail("salesEndAtLocal", "Sales must end after they start.");
        }
        if (end is { } en && en > latestEnd)
        {
            fail("salesEndAtLocal", $"Sales cannot continue after {whenLatest}.");
        }
        if (start is { } st && st >= latestEnd)
        {
            fail("salesStartAtLocal", $"Sales must start before {whenLatest}.");
        }
        return (start, end);
    }
}

/// <summary>Guards against capacity changes that would strand existing bookings (PRD §5.5).</summary>
public static class InventoryCapacity
{
    /// <summary>
    /// Refuses a capacity below the places already reserved or confirmed (PRD §5.5: reductions must
    /// not silently invalidate bookings). A database check constraint backs this up for races.
    /// </summary>
    public static void EnsureCoversHeld(int? newTotal, InventoryCounts current, string field, string what)
    {
        if (newTotal is { } total && total < current.Held)
        {
            throw CapacityBelowBooked(field, what, current.Held);
        }
    }

    public static DomainException CapacityBelowBooked(string field, string what, int? held) => new(
        ErrorCodes.CapacityBelowBooked,
        held is { } h
            ? $"{h} place(s) of {what} are already booked or held, so its capacity cannot go below {h}."
            : $"Places of {what} are already booked or held, so its capacity cannot be reduced that far.",
        ErrorType.Conflict,
        new Dictionary<string, string[]>
        {
            [field] = [held is { } n ? $"At least {n}: that many places are already booked or held." : "Too low for the places already booked or held."],
        });
}
