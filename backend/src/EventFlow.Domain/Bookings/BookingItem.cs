namespace EventFlow.Domain.Bookings;

/// <summary>
/// One line of a booking with what was bought and its price at that moment (snapshots): later
/// renames or price changes never alter an existing booking.
/// </summary>
public sealed class BookingItem
{
    public const int DescriptionMaxLength = 300;

    private BookingItem()
    {
        // for EF Core
    }

    internal BookingItem(Guid bookingId, BookingLineDraft line, string currencyCode, int sortOrder)
    {
        BookingId = bookingId;
        TicketTypeId = line.TicketTypeId;
        EventSlotId = line.EventSlotId;
        DescriptionSnapshot = line.Description.Trim();
        UnitPrice = line.UnitPrice;
        Quantity = line.Quantity;
        LineTotal = line.UnitPrice * line.Quantity;
        CurrencyCode = currencyCode;
        SortOrder = sortOrder;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();

    public Guid BookingId { get; private set; }

    public Guid? TicketTypeId { get; private set; }

    public Guid? EventSlotId { get; private set; }

    public string DescriptionSnapshot { get; private set; } = string.Empty;

    public decimal UnitPrice { get; private set; }

    public int Quantity { get; private set; }

    public decimal LineTotal { get; private set; }

    public string CurrencyCode { get; private set; } = string.Empty;

    /// <summary>Keeps lines in the order they were chosen.</summary>
    public int SortOrder { get; private set; }
}
