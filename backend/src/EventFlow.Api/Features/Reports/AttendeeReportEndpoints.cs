using EventFlow.Api.Features.Events;
using EventFlow.Application.Common;
using EventFlow.Application.Reporting;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Ticketing;
using FastEndpoints;

namespace EventFlow.Api.Features.Reports;

public sealed class AttendeeListRequest
{
    public Guid EventId { get; set; }

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 50;

    /// <summary>Part of a name or email, or a whole ticket code or booking number.</summary>
    public string? Search { get; set; }

    /// <summary>Confirmed (default), Active, Cancelled or All.</summary>
    public AttendeeScope Scope { get; set; } = AttendeeScope.Confirmed;

    /// <summary>true: only those checked in; false: only those not yet in.</summary>
    public bool? CheckedIn { get; set; }

    public AttendeeQuery ToQuery() => new(Search, Scope, CheckedIn);
}

public sealed record AttendeeAnswerResponse(Guid QuestionId, string Question, string Answer);

public sealed record AttendeeListItemResponse(
    Guid AttendeeId, string Name, string Email, string? Phone, string Admission, string? TicketCode, IssuedTicketStatus? TicketStatus,
    DateTimeOffset? CheckedInAtUtc, Guid BookingId, string BookingNumber, BookingStatus BookingStatus, string BookedByName, string BookedByEmail,
    DateTimeOffset BookedAtUtc, IReadOnlyList<AttendeeAnswerResponse> Answers)
{
    public static AttendeeListItemResponse From(AttendeeListItem a) => new(
        a.AttendeeId, a.Name, a.Email, a.Phone, a.Admission, a.TicketCode, a.TicketStatus, a.CheckedInAtUtc, a.BookingId, a.BookingNumber,
        a.BookingStatus, a.BookedByName, a.BookedByEmail, a.BookedAtUtc,
        a.Answers.Select(x => new AttendeeAnswerResponse(x.QuestionId, x.Question, x.Answer)).ToList());
}

public sealed record AttendeeListResponse(PageResponse<AttendeeListItemResponse> Attendees, string TimeZoneId);

/// <summary>The attendees of one of my events (PRD §15.9, FR-DASH-05).</summary>
public sealed class AttendeeListEndpoint : Endpoint<AttendeeListRequest, AttendeeListResponse>
{
    private readonly IAttendeeReportService _attendees;
    private readonly ICurrentUser _currentUser;

    public AttendeeListEndpoint(IAttendeeReportService attendees, ICurrentUser currentUser)
    {
        _attendees = attendees;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/organizer/events/{eventId:guid}/reports/attendees");
        Version(1);
        Description(b => b.WithTags("Reports").ProducesProblemDetails(StatusCodes.Status403Forbidden));
        Summary(s =>
        {
            s.Summary = "Attendees of one of my events, by name.";
            s.Description =
                $"One row per attendee (place), with their ticket, check-in, booking, who booked it and their answers. Paged: page, " +
                $"pageSize (max {PageRequest.MaxPageSize}). scope: Confirmed (default), Active, Cancelled or All; checkedIn: true/false; " +
                "search: part of a name or email, or a whole ticket code or booking number.";
        });
    }

    public override async Task HandleAsync(AttendeeListRequest req, CancellationToken ct)
    {
        var page = await _attendees.ListAsync(_currentUser.RequireUserId(), req.EventId, req.ToQuery(), new PageRequest(req.Page, req.PageSize), ct);
        await Send.OkAsync(new AttendeeListResponse(PageResponse.From(page.Attendees, AttendeeListItemResponse.From), page.TimeZoneId), ct);
    }
}

/// <summary>The same list as a CSV file for spreadsheets (FR-DASH-08). Every export is audited.</summary>
public sealed class AttendeeExportEndpoint : Endpoint<AttendeeListRequest>
{
    private readonly IAttendeeReportService _attendees;
    private readonly ICurrentUser _currentUser;

    public AttendeeExportEndpoint(IAttendeeReportService attendees, ICurrentUser currentUser)
    {
        _attendees = attendees;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/organizer/events/{eventId:guid}/reports/attendees/export");
        Version(1);
        Description(b => b.WithTags("Reports").Produces(StatusCodes.Status200OK, contentType: "text/csv").ProducesProblemDetails(StatusCodes.Status403Forbidden));
        Summary(s =>
        {
            s.Summary = "Download the attendee list as CSV.";
            s.Description =
                "Same filters as the list, without paging. UTF-8 with a byte-order mark, times in the event's time zone, one column per " +
                "attendee-form question; values that a spreadsheet would run as formulas are written as text. Each export is recorded in the audit log.";
        });
    }

    public override async Task HandleAsync(AttendeeListRequest req, CancellationToken ct)
    {
        var export = await _attendees.ExportCsvAsync(_currentUser.RequireUserId(), req.EventId, req.ToQuery(), ct);
        HttpContext.Response.Headers.CacheControl = "no-store";
        await Send.BytesAsync(export.Content, export.FileName, "text/csv; charset=utf-8", cancellation: ct);
    }
}
