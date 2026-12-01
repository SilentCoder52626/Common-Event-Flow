using EventFlow.Api.Features.Bookings;
using EventFlow.Api.Features.Events;
using EventFlow.Application.Common;
using EventFlow.Application.Ticketing;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Ticketing;
using FastEndpoints;

namespace EventFlow.Api.Features.Tickets;

public sealed record TicketResponse(
    Guid Id,
    string Code,
    Guid AttendeeId,
    string AttendeeName,
    string Admission,
    IssuedTicketStatus Status,
    DateTimeOffset IssuedAtUtc,
    DateTimeOffset? VoidedAtUtc)
{
    public static TicketResponse From(TicketView t) =>
        new(t.Id, t.Code, t.AttendeeId, t.AttendeeName, t.Admission, t.Status, t.IssuedAtUtc, t.VoidedAtUtc);
}

/// <summary>The tickets of one of my bookings (FR-CHK-01..04).</summary>
public sealed class ListBookingTicketsEndpoint : Endpoint<BookingRequest, IReadOnlyList<TicketResponse>>
{
    private readonly ITicketService _tickets;
    private readonly ICurrentUser _currentUser;

    public ListBookingTicketsEndpoint(ITicketService tickets, ICurrentUser currentUser)
    {
        _tickets = tickets;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/bookings/{bookingId:guid}/tickets");
        Version(1);
        Description(b => b.WithTags("Tickets").ProducesProblemDetails(StatusCodes.Status404NotFound));
        Summary(s =>
        {
            s.Summary = "Tickets of one of my bookings.";
            s.Description =
                "One per attendee once the booking is confirmed, in attendee order; none before. code is the ticket's public code " +
                "(for looking it up by hand); status Void once the booking is cancelled. Another person's booking: 404.";
        });
    }

    public override async Task HandleAsync(BookingRequest req, CancellationToken ct)
    {
        var tickets = await _tickets.ListForBookingAsync(_currentUser.RequireUserId(), req.BookingId, ct);
        await Send.OkAsync(tickets.Select(TicketResponse.From).ToList(), ct);
    }
}

public sealed record TicketEventResponse(
    Guid Id,
    string Slug,
    string Title,
    EventStatus Status,
    string TimeZoneId,
    EventInstantResponse StartsAt,
    EventInstantResponse EndsAt,
    EventMode Mode,
    string? VenueName,
    string? AddressLine,
    string? City);

/// <summary>QrCode: a PNG data URL to show at the door; null once the ticket is void.</summary>
public sealed record TicketDetailResponse(TicketResponse Ticket, Guid BookingId, string BookingNumber, TicketEventResponse Event, string? QrCode)
{
    public static TicketDetailResponse From(TicketDetailView v) => new(
        TicketResponse.From(v.Ticket),
        v.BookingId,
        v.BookingNumber,
        new TicketEventResponse(v.Event.Id, v.Event.Slug, v.Event.Title, v.Event.Status, v.Event.TimeZoneId,
            EventInstantResponse.From(v.Event.StartsAt), EventInstantResponse.From(v.Event.EndsAt), v.Event.Mode,
            v.Event.VenueName, v.Event.AddressLine, v.Event.City),
        v.QrCodePng is { } png ? $"data:image/png;base64,{Convert.ToBase64String(png)}" : null);
}

public sealed class TicketCodeRequest
{
    public string Code { get; set; } = string.Empty;
}

/// <summary>One of my tickets, with its QR code (PRD §15.8, FR-CHK-04).</summary>
public sealed class GetMyTicketEndpoint : Endpoint<TicketCodeRequest, TicketDetailResponse>
{
    private readonly ITicketService _tickets;
    private readonly ICurrentUser _currentUser;

    public GetMyTicketEndpoint(ITicketService tickets, ICurrentUser currentUser)
    {
        _tickets = tickets;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/tickets/{code}");
        Version(1);
        Description(b => b.WithTags("Tickets").ProducesProblemDetails(StatusCodes.Status404NotFound));
        Summary(s =>
        {
            s.Summary = "One of my tickets, with its QR code.";
            s.Description =
                "For the person who booked it; anyone else gets 404, so codes cannot be probed. qrCode is a PNG data URL carrying " +
                "only an opaque token (no personal data); it is null once the ticket is void. Not cached: the QR code admits its holder.";
        });
    }

    public override async Task HandleAsync(TicketCodeRequest req, CancellationToken ct)
    {
        var ticket = await _tickets.GetMineAsync(_currentUser.RequireUserId(), req.Code, ct);
        HttpContext.Response.Headers.CacheControl = "no-store";
        await Send.OkAsync(TicketDetailResponse.From(ticket), ct);
    }
}

public sealed record MyTicketResponse(
    TicketResponse Ticket,
    Guid BookingId,
    string EventTitle,
    string EventSlug,
    string TimeZoneId,
    EventInstantResponse StartsAt,
    EventInstantResponse EndsAt,
    string? VenueName,
    string? City,
    bool Upcoming)
{
    public static MyTicketResponse From(MyTicketView v) => new(
        TicketResponse.From(v.Ticket), v.BookingId, v.EventTitle, v.EventSlug, v.TimeZoneId,
        EventInstantResponse.From(v.StartsAt), EventInstantResponse.From(v.EndsAt), v.VenueName, v.City, v.Upcoming);
}

public sealed class ListMyTicketsRequest
{
    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;
}

/// <summary>All my tickets (FR-CHK-04).</summary>
public sealed class ListMyTicketsEndpoint : Endpoint<ListMyTicketsRequest, PageResponse<MyTicketResponse>>
{
    private readonly ITicketService _tickets;
    private readonly ICurrentUser _currentUser;

    public ListMyTicketsEndpoint(ITicketService tickets, ICurrentUser currentUser)
    {
        _tickets = tickets;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/tickets");
        Version(1);
        Description(b => b.WithTags("Tickets"));
        Summary(s =>
        {
            s.Summary = "My tickets, across all my bookings.";
            s.Description =
                "upcoming tickets (valid, event not over or cancelled) first, soonest first; then the rest, most recent first. " +
                $"Paged: page, pageSize (max {PageRequest.MaxPageSize}).";
        });
    }

    public override async Task HandleAsync(ListMyTicketsRequest req, CancellationToken ct)
    {
        var page = await _tickets.ListMineAsync(_currentUser.RequireUserId(), new PageRequest(req.Page, req.PageSize), ct);
        await Send.OkAsync(PageResponse.From(page, MyTicketResponse.From), ct);
    }
}
