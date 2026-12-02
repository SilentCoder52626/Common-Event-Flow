using EventFlow.Application.Catalog;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Inventory;
using EventFlow.Domain.Payments;

namespace EventFlow.Application.Reporting;

/// <summary>
/// Reports for an event's organizer (FR-DASH-02..04, 06, 09). Figures are the current state: a booking
/// cancelled since counts as cancelled, money received for it still counts as received (and its refund
/// as refunded).
/// </summary>
public interface IEventReportService
{
    Task<EventSummaryReport> SummaryAsync(Guid ownerUserId, Guid eventId, ReportFilter filter, CancellationToken cancellationToken);

    Task<EventSalesReport> SalesAsync(Guid ownerUserId, Guid eventId, ReportFilter filter, CancellationToken cancellationToken);
}

/// <summary>
/// Which bookings a report describes (FR-DASH-07); every figure then describes exactly those. From/To:
/// booked on these days (inclusive) in the event's time zone. TicketTypeId/SlotId: bookings that
/// include it. PaymentStatus: bookings whose payment is in it (free bookings have none). Empty: all.
/// </summary>
public sealed record ReportFilter(
    DateOnly? From = null,
    DateOnly? To = null,
    Guid? TicketTypeId = null,
    Guid? SlotId = null,
    BookingStatus? BookingStatus = null,
    PaymentStatus? PaymentStatus = null)
{
    public static readonly ReportFilter None = new();

    public bool IsEmpty => this == None;
}

public sealed record EventSummaryReport(
    Guid EventId,
    string Title,
    EventStatus Status,
    string TimeZoneId,
    BookingCounts Bookings,
    PlaceCounts Places,
    IReadOnlyList<MoneySummary> Money,
    CheckInCounts CheckIns,
    DateTimeOffset GeneratedAtUtc,
    bool Filtered);

/// <summary>Bookings (orders) by status; Total is all of them.</summary>
public sealed record BookingCounts(int Total, int Confirmed, int PendingPayment, int PaymentReview, int Cancelled, int Expired);

/// <summary>
/// Places (attendee quantities, not bookings) in the chosen bookings: Confirmed are sold, Held are
/// reserved while unpaid. Capacity and Remaining are always the whole event's (null without an
/// overall capacity): a filter does not change what can still be booked.
/// </summary>
public sealed record PlaceCounts(int? Capacity, int Confirmed, int Held, int? Remaining);

/// <summary>
/// One currency's money (FR-DASH-09): BookingValue is what the confirmed bookings are worth;
/// PaymentsReceived is money that actually came in (PaymentCount payments); Refunded went back,
/// RefundsInProgress is on its way back; Fees are the platform's share of what was kept;
/// Net = PaymentsReceived − Refunded − Fees.
/// </summary>
public sealed record MoneySummary(
    string CurrencyCode,
    decimal BookingValue,
    decimal PaymentsReceived,
    int PaymentCount,
    decimal Refunded,
    decimal RefundsInProgress,
    decimal Fees,
    decimal Net);

/// <summary>Valid tickets, how many holders are in, and the share of valid tickets checked in (0-1; 0 without tickets).</summary>
public sealed record CheckInCounts(int ValidTickets, int CheckedIn, int NotYetIn, decimal AttendanceRate);

public sealed record EventSalesReport(
    Guid EventId,
    string TimeZoneId,
    IReadOnlyList<TicketSales> Tickets,
    IReadOnlyList<SlotSales> Slots,
    IReadOnlyList<DailySales> Daily);

/// <summary>
/// One ticket type in the chosen bookings: places sold and held, and the value of the confirmed
/// bookings' lines for it; Allocated and Remaining are the whole ticket type's. In a combined event a
/// line counts for its ticket type and for its session alike.
/// </summary>
public sealed record TicketSales(
    Guid TicketTypeId,
    string Name,
    decimal Price,
    string CurrencyCode,
    TicketStatus Status,
    int Allocated,
    int Confirmed,
    int Held,
    int Remaining,
    decimal SalesValue,
    int Bookings);

public sealed record SlotSales(
    Guid SlotId,
    string Name,
    EventInstant StartsAt,
    EventInstant EndsAt,
    SlotStatus Status,
    int Capacity,
    int Confirmed,
    int Held,
    int Remaining,
    decimal SalesValue,
    int Bookings);

/// <summary>Confirmed bookings made on one day (in the event's time zone).</summary>
public sealed record DailySales(DateOnly Date, string CurrencyCode, int Bookings, int Places, decimal Value);
