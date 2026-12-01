using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Payments;

namespace EventFlow.Domain.Ticketing;

public enum CheckInMethod
{
    /// <summary>The ticket's QR code was scanned.</summary>
    QrScan,

    /// <summary>The ticket's code was typed in, or the ticket found by searching (FR-CHK-10).</summary>
    Manual,
}

public enum CheckInStatus
{
    /// <summary>The holder is in.</summary>
    Active,

    /// <summary>Undone by a person, with a reason (a mistaken scan); the ticket can be checked in again.</summary>
    Reversed,
}

/// <summary>
/// A ticket's holder admitted at the door (FR-CHK-06), with when, by whom and how. At most one active
/// check-in per ticket (FR-CHK-07, a filtered unique index); the only way to admit twice is to reverse
/// a check-in first, with a reason, which is audited.
/// </summary>
public sealed class CheckIn : IConcurrencyStamped
{
    public const int CorrectionReasonMaxLength = 500;

    private CheckIn()
    {
        // for EF Core
    }

    public CheckIn(IssuedTicket ticket, Guid operatorUserId, CheckInMethod method, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        IssuedTicketId = ticket.Id;
        EventId = ticket.EventId;
        CheckedInAtUtc = now;
        CheckedInByUserId = operatorUserId;
        Method = method;
        Status = CheckInStatus.Active;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();

    public Guid IssuedTicketId { get; private set; }

    public Guid EventId { get; private set; }

    public DateTimeOffset CheckedInAtUtc { get; private set; }

    public Guid CheckedInByUserId { get; private set; }

    public CheckInMethod Method { get; private set; }

    public CheckInStatus Status { get; private set; }

    public DateTimeOffset? ReversedAtUtc { get; private set; }

    public Guid? ReversedByUserId { get; private set; }

    public string? CorrectionReason { get; private set; }

    public Guid ConcurrencyStamp { get; private set; } = Guid.NewGuid();

    public void RenewConcurrencyStamp() => ConcurrencyStamp = Guid.NewGuid();

    /// <summary>The check-in was a mistake (wrong ticket scanned, holder turned away): undo it, saying why.</summary>
    public void Reverse(Guid operatorUserId, string reason, DateTimeOffset now)
    {
        var why = reason?.Trim();
        if (string.IsNullOrEmpty(why))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "Say why the check-in is being undone.", ErrorType.Validation,
                new Dictionary<string, string[]> { ["reason"] = ["Required."] });
        }
        if (Status != CheckInStatus.Active)
        {
            throw new DomainException(ErrorCodes.InvalidStatusTransition, "This check-in was already undone.", ErrorType.Conflict);
        }
        Status = CheckInStatus.Reversed;
        ReversedAtUtc = now;
        ReversedByUserId = operatorUserId;
        CorrectionReason = why.Length <= CorrectionReasonMaxLength ? why : why[..CorrectionReasonMaxLength];
    }
}

/// <summary>What the door is told about a ticket. Only Admit lets the holder in.</summary>
public enum CheckInOutcome
{
    Admit,
    NotFound,
    WrongEvent,
    EventCancelled,
    TicketVoid,
    Refunded,
    AlreadyCheckedIn,
    TooEarly,
    EventOver,
}

/// <summary>Everything the rules look at for one scan or typed code.</summary>
public sealed record CheckInSubject(
    Guid DoorEventId,
    IssuedTicket? Ticket,
    BookingStatus? BookingStatus,
    PaymentStatus? PaymentStatus,
    EventStatus EventStatus,
    DateTimeOffset StartsAtUtc,
    DateTimeOffset EndsAtUtc,
    CheckIn? ActiveCheckIn);

/// <summary>
/// The check-in rules (FR-CHK-05..08), in the order a door should explain a refusal: a ticket that
/// is unknown or for another event says nothing more about itself; then the event; then the ticket's
/// own validity; then a prior check-in; then the time.
/// </summary>
public static class CheckInRules
{
    /// <summary>Doors open well before the start (queues, early arrivals, multi-time-zone travel).</summary>
    public static readonly TimeSpan OpensBeforeStart = TimeSpan.FromHours(24);

    /// <summary>Late arrivals are still admitted for a while after the published end.</summary>
    public static readonly TimeSpan ClosesAfterEnd = TimeSpan.FromHours(12);

    public static CheckInOutcome Evaluate(CheckInSubject subject, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(subject);
        if (subject.Ticket is null)
        {
            return CheckInOutcome.NotFound;
        }
        if (subject.Ticket.EventId != subject.DoorEventId)
        {
            return CheckInOutcome.WrongEvent;
        }
        if (subject.EventStatus == EventStatus.Cancelled)
        {
            return CheckInOutcome.EventCancelled;
        }
        if (subject.Ticket.Status != IssuedTicketStatus.Valid || subject.BookingStatus != Bookings.BookingStatus.Confirmed)
        {
            return CheckInOutcome.TicketVoid;
        }
        if (subject.PaymentStatus == Payments.PaymentStatus.Refunded)
        {
            // FR-CHK-08: everything paid was given back, even if the booking was not cancelled.
            return CheckInOutcome.Refunded;
        }
        if (subject.ActiveCheckIn is not null)
        {
            return CheckInOutcome.AlreadyCheckedIn;
        }
        if (now < subject.StartsAtUtc - OpensBeforeStart)
        {
            return CheckInOutcome.TooEarly;
        }
        if (now > subject.EndsAtUtc + ClosesAfterEnd || subject.EventStatus == EventStatus.Completed)
        {
            return CheckInOutcome.EventOver;
        }
        return CheckInOutcome.Admit;
    }
}
