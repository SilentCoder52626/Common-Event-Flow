using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.Infrastructure.Inventory;

/// <summary>
/// Turns a database no-oversell rejection into the same 409 the domain gives. It happens when a
/// booking lands between loading an item and saving a capacity cut, so the domain check passed on
/// numbers that were already out of date.
/// </summary>
public static class InventoryConstraintViolation
{
    private static readonly (string Constraint, string Field, string What)[] Guards =
    [
        ("CK_Events_NoOversell", "capacity", "the event"),
        ("CK_TicketTypes_NoOversell", "allocatedQuantity", "this ticket"),
        ("CK_EventSlots_NoOversell", "capacity", "this time slot"),
    ];

    public static DomainException? Translate(DbUpdateException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var message = exception.InnerException?.Message;
        if (message is null)
        {
            return null;
        }

        foreach (var (constraint, field, what) in Guards)
        {
            if (message.Contains(constraint, StringComparison.Ordinal))
            {
                return InventoryCapacity.CapacityBelowBooked(field, what, held: null);
            }
        }
        return null;
    }
}
