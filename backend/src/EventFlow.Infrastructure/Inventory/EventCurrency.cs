using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.Infrastructure.Inventory;

/// <summary>The one currency an event's tickets and slots already use (if any), ignoring the item being edited.</summary>
internal static class EventCurrency
{
    public static async Task<string?> OfAsync(AppDbContext db, Guid eventId, Guid? excludingId, CancellationToken cancellationToken)
    {
        var fromTickets = await db.TicketTypes.AsNoTracking()
            .Where(t => t.EventId == eventId && t.Id != excludingId)
            .Select(t => t.CurrencyCode)
            .FirstOrDefaultAsync(cancellationToken);
        if (fromTickets is not null)
        {
            return fromTickets;
        }

        return await db.EventSlots.AsNoTracking()
            .Where(s => s.EventId == eventId && s.Id != excludingId && s.CurrencyCode != null)
            .Select(s => s.CurrencyCode)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
