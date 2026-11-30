using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Payments;

namespace EventFlow.Application.Bookings;

/// <summary>
/// A booking request (FR-BKG-01/02). Lines say what (no prices: the server prices them); attendees
/// follow the event's attendee form. IdempotencyKey identifies this checkout attempt: sending the same
/// request again with it returns the booking already made instead of a second one (FR-BKG-13).
/// </summary>
public sealed record CreateBookingCommand(
    Guid EventId,
    string? IdempotencyKey,
    IReadOnlyList<SelectedLine> Lines,
    IReadOnlyList<AttendeeSubmission>? Attendees);

/// <summary>Booking lifecycle for attendees. Failures throw DomainException.</summary>
public interface IBookingService
{
    /// <summary>
    /// Checks every rule (event open for booking, each ticket and slot on sale and matching the event,
    /// attendee details), prices it on the server, holds the places atomically and saves the booking:
    /// confirmed at once when free, otherwise PendingPayment until the hold expires. Replayed: true when
    /// the key was already used for this same request, in which case nothing new happens.
    /// </summary>
    Task<(BookingView Booking, bool Replayed)> CreateAsync(Guid userId, CreateBookingCommand command, CancellationToken cancellationToken);

    /// <summary>The user's bookings, newest first (FR-BKG-10).</summary>
    Task<PagedResult<BookingSummaryView>> ListMineAsync(Guid userId, PageRequest page, CancellationToken cancellationToken);

    /// <summary>One of the user's bookings with its event, policy and history. NOT_FOUND for anyone else's (FR-BKG-10/11).</summary>
    Task<BookingDetailView> GetMineAsync(Guid userId, Guid bookingId, CancellationToken cancellationToken);
}

/// <summary>A row of "My bookings".</summary>
public sealed record BookingSummaryView(
    Guid Id,
    string BookingNumber,
    BookingStatus Status,
    Guid EventId,
    string EventTitle,
    string EventSlug,
    string TimeZoneId,
    EventInstant StartsAt,
    int Places,
    decimal TotalAmount,
    string CurrencyCode,
    DateTimeOffset? ExpiresAtUtc,
    DateTimeOffset CreatedAtUtc);

/// <summary>The event a booking is for, as its holder sees it.</summary>
public sealed record BookedEventView(
    Guid Id,
    string Slug,
    string Title,
    EventStatus Status,
    string TimeZoneId,
    EventInstant StartsAt,
    EventInstant EndsAt,
    EventMode Mode,
    VenueView? Venue,
    BookedOnlineAccessView? Online);

/// <summary>Online join details: only for a confirmed booking of an event that is going ahead.</summary>
public sealed record BookedOnlineAccessView(MeetingPlatform Platform, string? JoinUrl, string? JoinInstructions);

/// <summary>The cancellation rules the booking was made under, and what they mean right now.</summary>
public sealed record BookingPolicyView(
    string Summary,
    int RefundPercent,
    bool CanCancelNow,
    DateTimeOffset? CancelUntilUtc);

public sealed record BookingStepView(BookingStatus? From, BookingStatus To, BookingActor By, string? Reason, DateTimeOffset AtUtc);

/// <summary>Payment is the booking's latest payment, if one was started; Refunds are newest first.</summary>
public sealed record BookingDetailView(
    BookingView Booking,
    BookedEventView Event,
    BookingPolicyView Policy,
    IReadOnlyList<BookingStepView> History,
    DateTimeOffset? CancelledAtUtc,
    string? CancellationReason,
    BookingPaymentView? Payment,
    IReadOnlyList<BookingRefundView> Refunds);

/// <summary>The booking's latest payment, as its payer sees it.</summary>
public sealed record BookingPaymentView(
    Guid Id,
    string Provider,
    PaymentStatus Status,
    decimal Amount,
    decimal RefundedAmount,
    string CurrencyCode,
    string? FailureMessage,
    DateTimeOffset CreatedAtUtc);

public sealed record BookingRefundView(Guid Id, decimal Amount, string CurrencyCode, RefundStatus Status, DateTimeOffset RequestedAtUtc, DateTimeOffset? CompletedAtUtc);

public sealed record BookingItemView(
    Guid Id, Guid? TicketTypeId, Guid? EventSlotId, string Description, decimal UnitPrice, int Quantity, decimal LineTotal);

public sealed record AttendeeAnswerView(Guid QuestionId, string Question, string Value);

public sealed record AttendeeView(Guid Id, Guid BookingItemId, string FullName, string Email, string? Phone, IReadOnlyList<AttendeeAnswerView> Answers);

/// <summary>A booking as its owner sees it.</summary>
public sealed record BookingView(
    Guid Id,
    string BookingNumber,
    Guid EventId,
    BookingStatus Status,
    bool PaymentRequired,
    string CurrencyCode,
    decimal Subtotal,
    decimal DiscountAmount,
    decimal FeeAmount,
    decimal TaxAmount,
    decimal TotalAmount,
    DateTimeOffset? ExpiresAtUtc,
    DateTimeOffset? ConfirmedAtUtc,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyList<BookingItemView> Items,
    IReadOnlyList<AttendeeView> Attendees)
{
    public static BookingView From(Booking b)
    {
        ArgumentNullException.ThrowIfNull(b);
        return new(
            b.Id, b.PublicBookingNumber, b.EventId, b.Status, b.PaymentRequired, b.CurrencyCode,
            b.Subtotal, b.DiscountAmount, b.FeeAmount, b.TaxAmount, b.TotalAmount,
            b.ExpiresAtUtc, b.ConfirmedAtUtc, b.CreatedAtUtc,
            b.Items.OrderBy(i => i.SortOrder)
                .Select(i => new BookingItemView(i.Id, i.TicketTypeId, i.EventSlotId, i.DescriptionSnapshot, i.UnitPrice, i.Quantity, i.LineTotal))
                .ToList(),
            b.Attendees
                .OrderBy(a => a.Position)
                .Select(a => new AttendeeView(a.Id, a.BookingItemId, a.FullName, a.Email, a.Phone,
                    a.Answers.Select(x => new AttendeeAnswerView(x.QuestionId, x.QuestionLabel, x.Value)).ToList()))
                .ToList());
    }
}
