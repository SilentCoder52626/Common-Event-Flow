using EventFlow.Domain.Bookings;

namespace EventFlow.Application.Bookings;

/// <summary>
/// What someone wants to book: which ticket and/or slot, and how many. Deliberately has no price,
/// fee or total: those come only from the server (FR-BKG-15).
/// </summary>
public sealed record SelectedLine(Guid? TicketTypeId, Guid? EventSlotId, int Quantity);

/// <summary>Prices a selection from the server's own records (FR-BKG-03). Failures throw DomainException.</summary>
public interface IBookingPricingService
{
    /// <summary>
    /// The order summary for a published event. Each line must match the event's booking model
    /// (a ticket; a slot; or a ticket with a slot) and refer to its public tickets and slots.
    /// Throws NOT_FOUND for unknown or unpublished events and VALIDATION_FAILED (keyed
    /// "lines[i].…") for a bad selection. Whether the places can actually be booked is checked when
    /// booking.
    /// </summary>
    Task<PriceQuote> QuoteAsync(Guid eventId, IReadOnlyList<SelectedLine> lines, Guid? userId, CancellationToken cancellationToken);
}
