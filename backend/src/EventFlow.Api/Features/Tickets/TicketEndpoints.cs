using EventFlow.Api.Features.Bookings;
using EventFlow.Application.Common;
using EventFlow.Application.Ticketing;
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
