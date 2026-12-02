using EventFlow.Application.Common;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Payments;
using EventFlow.Domain.Ticketing;

namespace EventFlow.Application.Admin;

/// <summary>Bookings across the platform, for support (FR-ADM-05). Read only; failures throw DomainException.</summary>
public interface IAdminBookingService
{
    /// <summary>Newest first.</summary>
    Task<PagedResult<AdminBookingRow>> SearchAsync(AdminBookingQuery query, PageRequest page, CancellationToken cancellationToken);

    /// <summary>Everything about one booking: lines, attendees and tickets, history, payments and refunds.</summary>
    Task<AdminBookingDetail> GetAsync(Guid bookingId, CancellationToken cancellationToken);
}

/// <summary>
/// Search is a booking number (any spacing or case, e.g. "ef 7k2m 9q4x"), or part of the booker's name or
/// email, or of the event's title.
/// </summary>
public sealed record AdminBookingQuery(string? Search = null, BookingStatus? Status = null, Guid? EventId = null);

public sealed record AdminBookingRow(
    Guid Id,
    string Number,
    BookingStatus Status,
    Guid EventId,
    string EventTitle,
    Guid UserId,
    string BookerName,
    string BookerEmail,
    int Places,
    decimal TotalAmount,
    string CurrencyCode,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ExpiresAtUtc);

public sealed record AdminBookingDetail(
    AdminBookingRow Booking,
    decimal Subtotal,
    decimal DiscountAmount,
    decimal FeeAmount,
    decimal TaxAmount,
    DateTimeOffset? ConfirmedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    string? CancellationReason,
    BookingActor? CancelledBy,
    IReadOnlyList<AdminBookingLine> Lines,
    IReadOnlyList<AdminAttendee> Attendees,
    IReadOnlyList<AdminBookingStatusChange> History,
    IReadOnlyList<AdminPaymentRow> Payments,
    IReadOnlyList<AdminRefund> Refunds);

public sealed record AdminBookingLine(string Description, int Quantity, decimal UnitPrice, decimal LineTotal, string CurrencyCode);

public sealed record AdminAttendee(
    Guid Id, string FullName, string Email, string? TicketCode, IssuedTicketStatus? TicketStatus, DateTimeOffset? CheckedInAtUtc);

public sealed record AdminBookingStatusChange(
    BookingStatus? From, BookingStatus To, BookingActor Actor, Guid? ChangedByUserId, string? Reason, DateTimeOffset AtUtc);

public sealed record AdminRefund(
    Guid Id,
    Guid PaymentId,
    Guid BookingId,
    decimal Amount,
    string CurrencyCode,
    string Reason,
    BookingActor RequestedBy,
    RefundStatus Status,
    string? ProviderRefundReference,
    string? FailureMessage,
    DateTimeOffset RequestedAtUtc,
    DateTimeOffset? CompletedAtUtc);
