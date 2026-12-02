using EventFlow.Application.Common;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Ticketing;

namespace EventFlow.Application.Reporting;

/// <summary>An event's attendee list for its organizer (FR-DASH-05), and its CSV export (FR-DASH-08, audited).</summary>
public interface IAttendeeReportService
{
    Task<AttendeeListPage> ListAsync(Guid ownerUserId, Guid eventId, AttendeeQuery query, PageRequest page, CancellationToken cancellationToken);

    /// <summary>Every matching attendee as a CSV file (no paging); the export is recorded in the audit log.</summary>
    Task<AttendeeExport> ExportCsvAsync(Guid ownerUserId, Guid eventId, AttendeeQuery query, CancellationToken cancellationToken);
}

/// <summary>Whose bookings to list: confirmed (the default), all still active, cancelled, or every one.</summary>
public enum AttendeeScope
{
    Confirmed,
    Active,
    Cancelled,
    All,
}

/// <summary>Search: part of a name or email, or a whole ticket code or booking number. CheckedIn: only those in (true) or not (false).</summary>
public sealed record AttendeeQuery(string? Search = null, AttendeeScope Scope = AttendeeScope.Confirmed, bool? CheckedIn = null);

public sealed record AttendeeAnswerItem(Guid QuestionId, string Question, string Answer);

public sealed record AttendeeListItem(
    Guid AttendeeId,
    string Name,
    string Email,
    string? Phone,
    string Admission,
    string? TicketCode,
    IssuedTicketStatus? TicketStatus,
    DateTimeOffset? CheckedInAtUtc,
    Guid BookingId,
    string BookingNumber,
    BookingStatus BookingStatus,
    string BookedByName,
    string BookedByEmail,
    DateTimeOffset BookedAtUtc,
    IReadOnlyList<AttendeeAnswerItem> Answers);

public sealed record AttendeeListPage(PagedResult<AttendeeListItem> Attendees, string TimeZoneId);

public sealed record AttendeeExport(string FileName, byte[] Content, int Rows);
