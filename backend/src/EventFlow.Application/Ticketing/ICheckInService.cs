using EventFlow.Application.Common;
using EventFlow.Domain.Ticketing;

namespace EventFlow.Application.Ticketing;

/// <summary>
/// Checking ticket holders in at an event's door (FR-CHK-05..10, PRD §13.5), for its organizer. Every
/// answer about a ticket is a <see cref="CheckInResult"/>: a refusal is an answer for the door, not an error.
/// </summary>
public interface ICheckInService
{
    /// <summary>What checking this ticket in would do, without doing it.</summary>
    Task<CheckInResult> ValidateAsync(Guid operatorUserId, Guid eventId, CheckInInput input, CancellationToken cancellationToken);

    /// <summary>Checks the ticket's holder in if the rules allow; once only, however many scanners try at once.</summary>
    Task<CheckInResult> CheckInAsync(Guid operatorUserId, Guid eventId, CheckInInput input, CancellationToken cancellationToken);

    /// <summary>Undoes a mistaken check-in, with a reason (audited). The ticket can then be checked in again.</summary>
    Task<CheckInView> ReverseAsync(Guid operatorUserId, Guid eventId, Guid checkInId, string reason, CancellationToken cancellationToken);

    /// <summary>The event's check-ins, newest first, including undone ones.</summary>
    Task<PagedResult<CheckInView>> ListAsync(Guid operatorUserId, Guid eventId, PageRequest page, CancellationToken cancellationToken);

    /// <summary>
    /// Finds this event's tickets by attendee name or email (contains), or exactly by ticket code or
    /// booking number (FR-CHK-10), for checking in by hand. At most 20, valid ones first.
    /// </summary>
    Task<IReadOnlyList<CheckInCandidate>> SearchAsync(Guid operatorUserId, Guid eventId, string query, CancellationToken cancellationToken);

    /// <summary>How many valid tickets the event has and how many holders are in (FR-DASH-06).</summary>
    Task<CheckInSummary> SummaryAsync(Guid operatorUserId, Guid eventId, CancellationToken cancellationToken);
}

/// <summary>Exactly one: the scanned QR code's text, or a ticket code typed in.</summary>
public sealed record CheckInInput(string? Qr, string? Code);

/// <summary>
/// Ticket is shown only for tickets of this event (never for unknown or other events' tickets).
/// CheckIn is the new check-in (Admit on check-in) or the earlier one (AlreadyCheckedIn).
/// </summary>
public sealed record CheckInResult(CheckInOutcome Outcome, bool Admitted, string Message, CheckInTicketView? Ticket, CheckInView? CheckIn);

public sealed record CheckInTicketView(Guid Id, string Code, string AttendeeName, string Admission, string BookingNumber);

public sealed record CheckInView(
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
    string? CorrectionReason);

public sealed record CheckInSummary(int ValidTickets, int CheckedIn);

/// <summary>A ticket found by searching, with whether its holder is already in.</summary>
public sealed record CheckInCandidate(
    Guid TicketId,
    string Code,
    string AttendeeName,
    string AttendeeEmail,
    string Admission,
    string BookingNumber,
    IssuedTicketStatus Status,
    DateTimeOffset? CheckedInAtUtc);
