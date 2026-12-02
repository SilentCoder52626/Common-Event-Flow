using EventFlow.Api.Features.Events;
using EventFlow.Application.Common;
using EventFlow.Application.Reporting;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Inventory;
using FastEndpoints;

namespace EventFlow.Api.Features.Reports;

public sealed record BookingCountsResponse(int Total, int Confirmed, int PendingPayment, int PaymentReview, int Cancelled, int Expired);

public sealed record PlaceCountsResponse(int? Capacity, int Confirmed, int Held, int? Remaining);

public sealed record MoneySummaryResponse(
    string CurrencyCode, decimal BookingValue, decimal PaymentsReceived, int PaymentCount, decimal Refunded, decimal RefundsInProgress,
    decimal Fees, decimal Net);

public sealed record CheckInCountsResponse(int ValidTickets, int CheckedIn, int NotYetIn, decimal AttendanceRate);

public sealed record EventSummaryResponse(
    Guid EventId,
    string Title,
    EventStatus Status,
    string TimeZoneId,
    BookingCountsResponse Bookings,
    PlaceCountsResponse Places,
    IReadOnlyList<MoneySummaryResponse> Money,
    CheckInCountsResponse CheckIns,
    DateTimeOffset GeneratedAtUtc)
{
    public static EventSummaryResponse From(EventSummaryReport r) => new(
        r.EventId, r.Title, r.Status, r.TimeZoneId,
        new BookingCountsResponse(r.Bookings.Total, r.Bookings.Confirmed, r.Bookings.PendingPayment, r.Bookings.PaymentReview, r.Bookings.Cancelled, r.Bookings.Expired),
        new PlaceCountsResponse(r.Places.Capacity, r.Places.Confirmed, r.Places.Held, r.Places.Remaining),
        r.Money.Select(m => new MoneySummaryResponse(m.CurrencyCode, m.BookingValue, m.PaymentsReceived, m.PaymentCount, m.Refunded, m.RefundsInProgress, m.Fees, m.Net)).ToList(),
        new CheckInCountsResponse(r.CheckIns.ValidTickets, r.CheckIns.CheckedIn, r.CheckIns.NotYetIn, r.CheckIns.AttendanceRate),
        r.GeneratedAtUtc);
}

public sealed record TicketSalesResponse(
    Guid TicketTypeId, string Name, decimal Price, string CurrencyCode, TicketStatus Status, int Allocated, int Confirmed, int Held, int Remaining,
    decimal SalesValue, int Bookings);

public sealed record SlotSalesResponse(
    Guid SlotId, string Name, EventInstantResponse StartsAt, EventInstantResponse EndsAt, SlotStatus Status, int Capacity, int Confirmed, int Held,
    int Remaining, decimal SalesValue, int Bookings);

public sealed record DailySalesResponse(DateOnly Date, string CurrencyCode, int Bookings, int Places, decimal Value);

public sealed record EventSalesResponse(
    Guid EventId, string TimeZoneId, IReadOnlyList<TicketSalesResponse> Tickets, IReadOnlyList<SlotSalesResponse> Slots, IReadOnlyList<DailySalesResponse> Daily)
{
    public static EventSalesResponse From(EventSalesReport r) => new(
        r.EventId, r.TimeZoneId,
        r.Tickets.Select(t => new TicketSalesResponse(t.TicketTypeId, t.Name, t.Price, t.CurrencyCode, t.Status, t.Allocated, t.Confirmed, t.Held, t.Remaining, t.SalesValue, t.Bookings)).ToList(),
        r.Slots.Select(s => new SlotSalesResponse(s.SlotId, s.Name, EventInstantResponse.From(s.StartsAt), EventInstantResponse.From(s.EndsAt), s.Status, s.Capacity, s.Confirmed, s.Held, s.Remaining, s.SalesValue, s.Bookings)).ToList(),
        r.Daily.Select(d => new DailySalesResponse(d.Date, d.CurrencyCode, d.Bookings, d.Places, d.Value)).ToList());
}

/// <summary>An event at a glance for its organizer (PRD §15.9, FR-DASH-02/04/06/09).</summary>
public sealed class EventSummaryReportEndpoint : Endpoint<GetEventRequest, EventSummaryResponse>
{
    private readonly IEventReportService _reports;
    private readonly ICurrentUser _currentUser;

    public EventSummaryReportEndpoint(IEventReportService reports, ICurrentUser currentUser)
    {
        _reports = reports;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/organizer/events/{eventId:guid}/reports/summary");
        Version(1);
        Description(b => b.WithTags("Reports").ProducesProblemDetails(StatusCodes.Status403Forbidden));
        Summary(s =>
        {
            s.Summary = "Bookings, places, money and check-ins for one of my events.";
            s.Description =
                "bookings counts orders by status; places counts attendee places (confirmed sold, held while unpaid, remaining). " +
                "money, per currency: bookingValue (confirmed bookings now), paymentsReceived (money that came in, even for bookings " +
                "cancelled since), refunded and refundsInProgress, fees (the platform's share of what was kept) and net = received − " +
                "refunded − fees. checkIns: valid tickets, checked in, attendanceRate 0-1.";
        });
    }

    public override async Task HandleAsync(GetEventRequest req, CancellationToken ct) =>
        await Send.OkAsync(EventSummaryResponse.From(await _reports.SummaryAsync(_currentUser.RequireUserId(), req.EventId, ct)), ct);
}

/// <summary>Sales by ticket type, session and day (PRD §15.9, FR-DASH-03).</summary>
public sealed class EventSalesReportEndpoint : Endpoint<GetEventRequest, EventSalesResponse>
{
    private readonly IEventReportService _reports;
    private readonly ICurrentUser _currentUser;

    public EventSalesReportEndpoint(IEventReportService reports, ICurrentUser currentUser)
    {
        _reports = reports;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/organizer/events/{eventId:guid}/reports/sales");
        Version(1);
        Description(b => b.WithTags("Reports").ProducesProblemDetails(StatusCodes.Status403Forbidden));
        Summary(s =>
        {
            s.Summary = "Sales of one of my events by ticket type, session and day.";
            s.Description =
                "Per ticket type and session: places confirmed, held and remaining, and the value of confirmed bookings' lines (a " +
                "line for a ticket in a session counts for both). daily: bookings confirmed per day in the event's time zone that are " +
                "still confirmed.";
        });
    }

    public override async Task HandleAsync(GetEventRequest req, CancellationToken ct) =>
        await Send.OkAsync(EventSalesResponse.From(await _reports.SalesAsync(_currentUser.RequireUserId(), req.EventId, ct)), ct);
}
