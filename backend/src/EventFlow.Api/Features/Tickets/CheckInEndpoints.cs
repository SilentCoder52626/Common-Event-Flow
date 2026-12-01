using EventFlow.Api.Features.Events;
using EventFlow.Application.Common;
using EventFlow.Application.Ticketing;
using EventFlow.Domain.Ticketing;
using FastEndpoints;

namespace EventFlow.Api.Features.Tickets;

public sealed class CheckInRequest
{
    public Guid EventId { get; set; }

    /// <summary>The scanned QR code's text ("EFT1.…").</summary>
    public string? Qr { get; set; }

    /// <summary>Or a ticket code typed in ("TK-7K3M9-QX2AB"; spaces and case do not matter).</summary>
    public string? Code { get; set; }
}

public sealed record CheckInTicketResponse(Guid Id, string Code, string AttendeeName, string Admission, string BookingNumber);

public sealed record CheckInResponse(
    Guid Id,
    Guid TicketId,
    string TicketCode,
    string AttendeeName,
    string Admission,
    DateTimeOffset CheckedInAtUtc,
    string CheckedInBy,
    CheckInMethod Method,
    CheckInStatus Status,
    DateTimeOffset? ReversedAtUtc,
    string? CorrectionReason)
{
    public static CheckInResponse From(CheckInView c) => new(
        c.Id, c.TicketId, c.TicketCode, c.AttendeeName, c.Admission, c.CheckedInAtUtc, c.CheckedInBy, c.Method, c.Status, c.ReversedAtUtc,
        c.CorrectionReason);
}

public sealed record CheckInResultResponse(
    CheckInOutcome Outcome, bool Admitted, string Message, CheckInTicketResponse? Ticket, CheckInResponse? CheckIn)
{
    public static CheckInResultResponse From(CheckInResult r) => new(
        r.Outcome, r.Admitted, r.Message,
        r.Ticket is { } t ? new CheckInTicketResponse(t.Id, t.Code, t.AttendeeName, t.Admission, t.BookingNumber) : null,
        r.CheckIn is { } c ? CheckInResponse.From(c) : null);
}

internal static class CheckInDocs
{
    public const string Outcomes =
        "Always 200 with an outcome, since a refusal is an answer for the door: Admit, NotFound, WrongEvent, EventCancelled, " +
        "TicketVoid, Refunded, AlreadyCheckedIn (checkIn says when and by whom), TooEarly (opens 24 h before the start), EventOver " +
        "(closes 12 h after the end). ticket is set only for this event's tickets. Send exactly one of qr and code (400 otherwise); " +
        "403 for an event you do not manage.";
}

/// <summary>Looks at a ticket without checking it in (PRD §15.8).</summary>
public sealed class ValidateCheckInEndpoint : Endpoint<CheckInRequest, CheckInResultResponse>
{
    private readonly ICheckInService _checkIns;
    private readonly ICurrentUser _currentUser;

    public ValidateCheckInEndpoint(ICheckInService checkIns, ICurrentUser currentUser)
    {
        _checkIns = checkIns;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Post("/organizer/events/{eventId:guid}/check-ins/validate");
        Version(1);
        Description(b => b.WithTags("Check-in").ProducesProblemDetails(StatusCodes.Status400BadRequest).ProducesProblemDetails(StatusCodes.Status403Forbidden));
        Summary(s =>
        {
            s.Summary = "Check a ticket at the door without admitting it.";
            s.Description = CheckInDocs.Outcomes;
        });
    }

    public override async Task HandleAsync(CheckInRequest req, CancellationToken ct) =>
        await Send.OkAsync(CheckInResultResponse.From(
            await _checkIns.ValidateAsync(_currentUser.RequireUserId(), req.EventId, new CheckInInput(req.Qr, req.Code), ct)), ct);
}

/// <summary>Checks a ticket's holder in (FR-CHK-05..07, PRD §13.5).</summary>
public sealed class CheckInEndpoint : Endpoint<CheckInRequest, CheckInResultResponse>
{
    private readonly ICheckInService _checkIns;
    private readonly ICurrentUser _currentUser;

    public CheckInEndpoint(ICheckInService checkIns, ICurrentUser currentUser)
    {
        _checkIns = checkIns;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Post("/organizer/events/{eventId:guid}/check-ins");
        Version(1);
        Description(b => b.WithTags("Check-in").ProducesProblemDetails(StatusCodes.Status400BadRequest).ProducesProblemDetails(StatusCodes.Status403Forbidden));
        Summary(s =>
        {
            s.Summary = "Check a ticket's holder in.";
            s.Description =
                "Admits once: the same ticket scanned again (or at two doors at once) answers AlreadyCheckedIn. Records the time, " +
                "your account and the method (QR scan, or Manual for a typed code; manual check-ins are audited). " + CheckInDocs.Outcomes;
        });
    }

    public override async Task HandleAsync(CheckInRequest req, CancellationToken ct) =>
        await Send.OkAsync(CheckInResultResponse.From(
            await _checkIns.CheckInAsync(_currentUser.RequireUserId(), req.EventId, new CheckInInput(req.Qr, req.Code), ct)), ct);
}

public sealed class ListCheckInsRequest
{
    public Guid EventId { get; set; }

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;
}

public sealed class ListCheckInsEndpoint : Endpoint<ListCheckInsRequest, PageResponse<CheckInResponse>>
{
    private readonly ICheckInService _checkIns;
    private readonly ICurrentUser _currentUser;

    public ListCheckInsEndpoint(ICheckInService checkIns, ICurrentUser currentUser)
    {
        _checkIns = checkIns;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/organizer/events/{eventId:guid}/check-ins");
        Version(1);
        Description(b => b.WithTags("Check-in").ProducesProblemDetails(StatusCodes.Status403Forbidden));
        Summary(s =>
        {
            s.Summary = "The event's check-ins, newest first.";
            s.Description = $"Includes undone (Reversed) ones with their reason. Paged: page, pageSize (max {PageRequest.MaxPageSize}).";
        });
    }

    public override async Task HandleAsync(ListCheckInsRequest req, CancellationToken ct)
    {
        var page = await _checkIns.ListAsync(_currentUser.RequireUserId(), req.EventId, new PageRequest(req.Page, req.PageSize), ct);
        await Send.OkAsync(PageResponse.From(page, CheckInResponse.From), ct);
    }
}

public sealed record CheckInSummaryResponse(int ValidTickets, int CheckedIn);

public sealed class CheckInSummaryEndpoint : Endpoint<GetEventRequest, CheckInSummaryResponse>
{
    private readonly ICheckInService _checkIns;
    private readonly ICurrentUser _currentUser;

    public CheckInSummaryEndpoint(ICheckInService checkIns, ICurrentUser currentUser)
    {
        _checkIns = checkIns;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/organizer/events/{eventId:guid}/check-ins/summary");
        Version(1);
        Description(b => b.WithTags("Check-in").ProducesProblemDetails(StatusCodes.Status403Forbidden));
        Summary(s => s.Summary = "How many valid tickets the event has, and how many holders are checked in.");
    }

    public override async Task HandleAsync(GetEventRequest req, CancellationToken ct)
    {
        var summary = await _checkIns.SummaryAsync(_currentUser.RequireUserId(), req.EventId, ct);
        await Send.OkAsync(new CheckInSummaryResponse(summary.ValidTickets, summary.CheckedIn), ct);
    }
}

public sealed class ReverseCheckInRequest
{
    public Guid EventId { get; set; }

    public Guid CheckInId { get; set; }

    /// <summary>Required: why the check-in is being undone (audited).</summary>
    public string Reason { get; set; } = string.Empty;
}

public sealed class ReverseCheckInEndpoint : Endpoint<ReverseCheckInRequest, CheckInResponse>
{
    private readonly ICheckInService _checkIns;
    private readonly ICurrentUser _currentUser;

    public ReverseCheckInEndpoint(ICheckInService checkIns, ICurrentUser currentUser)
    {
        _checkIns = checkIns;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Post("/organizer/events/{eventId:guid}/check-ins/{checkInId:guid}/reverse");
        Version(1);
        Description(b => b
            .WithTags("Check-in")
            .ProducesProblemDetails(StatusCodes.Status400BadRequest)
            .ProducesProblemDetails(StatusCodes.Status403Forbidden)
            .ProducesProblemDetails(StatusCodes.Status404NotFound)
            .ProducesProblemDetails(StatusCodes.Status409Conflict));
        Summary(s =>
        {
            s.Summary = "Undo a mistaken check-in, with a reason.";
            s.Description = "The ticket can then be checked in again. Audited. Already undone: 409 INVALID_STATUS_TRANSITION.";
        });
    }

    public override async Task HandleAsync(ReverseCheckInRequest req, CancellationToken ct) =>
        await Send.OkAsync(CheckInResponse.From(
            await _checkIns.ReverseAsync(_currentUser.RequireUserId(), req.EventId, req.CheckInId, req.Reason, ct)), ct);
}

public sealed class SearchCheckInRequest
{
    public Guid EventId { get; set; }

    /// <summary>A name or email (part of it), a ticket code or a booking number.</summary>
    public string Q { get; set; } = string.Empty;
}

public sealed record CheckInCandidateResponse(
    Guid TicketId,
    string Code,
    string AttendeeName,
    string AttendeeEmail,
    string Admission,
    string BookingNumber,
    IssuedTicketStatus Status,
    DateTimeOffset? CheckedInAtUtc);

/// <summary>Finds tickets to check in by hand (FR-CHK-10).</summary>
public sealed class SearchCheckInEndpoint : Endpoint<SearchCheckInRequest, IReadOnlyList<CheckInCandidateResponse>>
{
    private readonly ICheckInService _checkIns;
    private readonly ICurrentUser _currentUser;

    public SearchCheckInEndpoint(ICheckInService checkIns, ICurrentUser currentUser)
    {
        _checkIns = checkIns;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/organizer/events/{eventId:guid}/check-ins/search");
        Version(1);
        Description(b => b.WithTags("Check-in").ProducesProblemDetails(StatusCodes.Status400BadRequest).ProducesProblemDetails(StatusCodes.Status403Forbidden));
        Summary(s =>
        {
            s.Summary = "Find this event's tickets by attendee, ticket code or booking number.";
            s.Description = "q: 2-100 characters; names and emails match in part, codes and booking numbers exactly. At most 20, valid ones first.";
        });
    }

    public override async Task HandleAsync(SearchCheckInRequest req, CancellationToken ct)
    {
        var found = await _checkIns.SearchAsync(_currentUser.RequireUserId(), req.EventId, req.Q, ct);
        await Send.OkAsync(found.Select(c => new CheckInCandidateResponse(
            c.TicketId, c.Code, c.AttendeeName, c.AttendeeEmail, c.Admission, c.BookingNumber, c.Status, c.CheckedInAtUtc)).ToList(), ct);
    }
}
