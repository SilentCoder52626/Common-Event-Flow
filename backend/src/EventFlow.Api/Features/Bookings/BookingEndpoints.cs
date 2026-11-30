using System.Globalization;
using System.Text.Json;
using EventFlow.Api.Features.Events;
using EventFlow.Api.Infrastructure.RateLimiting;
using EventFlow.Application.Bookings;
using EventFlow.Application.Common;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Payments;
using FastEndpoints;

namespace EventFlow.Api.Features.Bookings;

/// <summary>
/// A booking request. No prices: the server prices every line. Send a new random idempotency key per
/// checkout (header "Idempotency-Key", or the body field) and the same key when retrying it.
/// </summary>
public sealed class CreateBookingRequest
{
    public Guid EventId { get; set; }

    public string? IdempotencyKey { get; set; }

    [FromHeader("Idempotency-Key", isRequired: false)]
    public string? IdempotencyKeyHeader { get; set; }

    public List<QuoteLineRequest>? Lines { get; set; }

    /// <summary>
    /// Per the event's attendee form: BookerOnly takes none or one (the lead attendee, e.g. with
    /// answers); EveryAttendee takes one per place, each with lineIndex, fullName and email.
    /// </summary>
    public List<AttendeeRequest>? Attendees { get; set; }

    public CreateBookingCommand ToCommand()
    {
        var header = IdempotencyKeyHeader?.Trim();
        var body = IdempotencyKey?.Trim();
        if (!string.IsNullOrEmpty(header) && !string.IsNullOrEmpty(body) && header != body)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "Send one idempotency key.", ErrorType.Validation,
                new Dictionary<string, string[]> { ["idempotencyKey"] = ["The header and the body carry different keys."] });
        }
        return new CreateBookingCommand(
            EventId,
            string.IsNullOrEmpty(header) ? body : header,
            (Lines ?? []).Select(l => new SelectedLine(l.TicketTypeId, l.EventSlotId, l.Quantity)).ToList(),
            Attendees?.Select(a => a.ToSubmission()).ToList());
    }
}

public sealed class AttendeeRequest
{
    /// <summary>Index into "lines": the ticket/slot whose place this attendee takes.</summary>
    public int LineIndex { get; set; }

    public string? FullName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public List<AnswerRequest>? Answers { get; set; }

    public AttendeeSubmission ToSubmission() =>
        new(LineIndex, FullName, Email, Phone, Answers?.Select(a => a.ToInput()).ToList());
}

/// <summary>An answer: "value" (text, number or true/false), or "values" for a multiple-choice question.</summary>
public sealed class AnswerRequest
{
    public Guid QuestionId { get; set; }
    public JsonElement? Value { get; set; }
    public List<string>? Values { get; set; }

    public AnswerInput ToInput() => new(QuestionId, Values ?? (Value is { } v ? [Text(v)] : []));

    private static string Text(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => v.GetString() ?? string.Empty,
        JsonValueKind.Number => v.GetDecimal().ToString(CultureInfo.InvariantCulture),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => string.Empty,
    };
}

public sealed record BookingItemResponse(
    Guid Id, Guid? TicketTypeId, Guid? EventSlotId, string Description, decimal UnitPrice, int Quantity, decimal LineTotal);

public sealed record AttendeeAnswerResponse(Guid QuestionId, string Question, string Value);

public sealed record AttendeeResponse(Guid Id, Guid BookingItemId, string FullName, string Email, string? Phone, IReadOnlyList<AttendeeAnswerResponse> Answers);

public sealed record BookingResponse(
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
    IReadOnlyList<BookingItemResponse> Items,
    IReadOnlyList<AttendeeResponse> Attendees)
{
    public static BookingResponse From(BookingView b) => new(
        b.Id, b.BookingNumber, b.EventId, b.Status, b.PaymentRequired, b.CurrencyCode, b.Subtotal, b.DiscountAmount, b.FeeAmount,
        b.TaxAmount, b.TotalAmount, b.ExpiresAtUtc, b.ConfirmedAtUtc, b.CreatedAtUtc,
        b.Items.Select(i => new BookingItemResponse(i.Id, i.TicketTypeId, i.EventSlotId, i.Description, i.UnitPrice, i.Quantity, i.LineTotal)).ToList(),
        b.Attendees.Select(a => new AttendeeResponse(a.Id, a.BookingItemId, a.FullName, a.Email, a.Phone,
            a.Answers.Select(x => new AttendeeAnswerResponse(x.QuestionId, x.Question, x.Value)).ToList())).ToList());
}

/// <summary>Book places (FR-BKG-01..07, FR-BKG-13).</summary>
public sealed class CreateBookingEndpoint : Endpoint<CreateBookingRequest, BookingResponse>
{
    public const string ReplayedHeader = "Idempotent-Replayed";

    private readonly IBookingService _bookings;
    private readonly ICurrentUser _currentUser;

    public CreateBookingEndpoint(IBookingService bookings, ICurrentUser currentUser)
    {
        _bookings = bookings;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Post("/bookings");
        Version(1);
        Options(x => x.RequireRateLimiting(RateLimitPolicies.Bookings));
        Description(b => b
            .WithTags("Bookings")
            .Produces<BookingResponse>(StatusCodes.Status201Created)
            .ProducesProblemDetails(StatusCodes.Status400BadRequest)
            .ProducesProblemDetails(StatusCodes.Status404NotFound)
            .ProducesProblemDetails(StatusCodes.Status409Conflict)
            .ProducesProblemDetails(StatusCodes.Status422UnprocessableEntity));
        Summary(s =>
        {
            s.Summary = "Book places at an event.";
            s.Description =
                "Sign-in required. Lines as for the quote; attendees as the event's attendee form asks. The server prices " +
                "everything and holds the places atomically. Free bookings are Confirmed at once; paid ones are " +
                "PendingPayment until expiresAtUtc. 201 for a new booking. Retrying with the same idempotency key returns " +
                $"the same booking (200, header {ReplayedHeader}: true); the same key with a different request is 409 " +
                "DUPLICATE_REQUEST. Other errors: 409 TICKET_SOLD_OUT / SLOT_SOLD_OUT / EVENT_CAPACITY_EXCEEDED, 422 " +
                "NOT_ON_SALE / BOOKING_WINDOW_CLOSED / EVENT_NOT_BOOKABLE / BOOKING_LIMIT_EXCEEDED (each ticket and slot's minimum " +
                "and maximum per order; its maximum also caps one person's total across their bookings), 400 for invalid lines " +
                "or attendee details, 429 RATE_LIMITED for too many attempts per minute.";
        });
    }

    public override async Task HandleAsync(CreateBookingRequest req, CancellationToken ct)
    {
        var (booking, replayed) = await _bookings.CreateAsync(_currentUser.RequireUserId(), req.ToCommand(), ct);
        if (replayed)
        {
            HttpContext.Response.Headers[ReplayedHeader] = "true";
            await Send.OkAsync(BookingResponse.From(booking), ct);
        }
        else
        {
            await Send.ResponseAsync(BookingResponse.From(booking), StatusCodes.Status201Created, ct);
        }
    }
}

public sealed class ListMyBookingsRequest
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public sealed record BookingSummaryResponse(
    Guid Id,
    string BookingNumber,
    BookingStatus Status,
    Guid EventId,
    string EventTitle,
    string EventSlug,
    string TimeZoneId,
    EventInstantResponse StartsAt,
    int Places,
    decimal TotalAmount,
    string CurrencyCode,
    DateTimeOffset? ExpiresAtUtc,
    DateTimeOffset CreatedAtUtc)
{
    public static BookingSummaryResponse From(BookingSummaryView v) => new(
        v.Id, v.BookingNumber, v.Status, v.EventId, v.EventTitle, v.EventSlug, v.TimeZoneId, EventInstantResponse.From(v.StartsAt),
        v.Places, v.TotalAmount, v.CurrencyCode, v.ExpiresAtUtc, v.CreatedAtUtc);
}

public sealed record BookedOnlineAccessResponse(MeetingPlatform Platform, string? JoinUrl, string? JoinInstructions);

public sealed record BookedEventResponse(
    Guid Id, string Slug, string Title, EventStatus Status, string TimeZoneId, EventInstantResponse StartsAt, EventInstantResponse EndsAt,
    EventMode Mode, VenueResponse? Venue, BookedOnlineAccessResponse? Online);

public sealed record BookingPolicyResponse(string Summary, int RefundPercent, bool CanCancelNow, DateTimeOffset? CancelUntilUtc);

public sealed record BookingStepResponse(BookingStatus? From, BookingStatus To, BookingActor By, string? Reason, DateTimeOffset AtUtc);

public sealed record BookingDetailResponse(
    BookingResponse Booking,
    BookedEventResponse Event,
    BookingPolicyResponse Policy,
    IReadOnlyList<BookingStepResponse> History,
    DateTimeOffset? CancelledAtUtc,
    string? CancellationReason,
    BookingPaymentResponse? Payment,
    IReadOnlyList<BookingRefundResponse> Refunds)
{
    public static BookingDetailResponse From(BookingDetailView v) => new(
        BookingResponse.From(v.Booking),
        new BookedEventResponse(
            v.Event.Id, v.Event.Slug, v.Event.Title, v.Event.Status, v.Event.TimeZoneId,
            EventInstantResponse.From(v.Event.StartsAt), EventInstantResponse.From(v.Event.EndsAt), v.Event.Mode,
            VenueResponse.From(v.Event.Venue),
            v.Event.Online is { } o ? new BookedOnlineAccessResponse(o.Platform, o.JoinUrl, o.JoinInstructions) : null),
        new BookingPolicyResponse(v.Policy.Summary, v.Policy.RefundPercent, v.Policy.CanCancelNow, v.Policy.CancelUntilUtc),
        v.History.Select(h => new BookingStepResponse(h.From, h.To, h.By, h.Reason, h.AtUtc)).ToList(),
        v.CancelledAtUtc,
        v.CancellationReason,
        v.Payment is { } p
            ? new BookingPaymentResponse(p.Id, p.Provider, p.Status, p.Amount, p.RefundedAmount, p.CurrencyCode, p.FailureMessage, p.CreatedAtUtc)
            : null,
        v.Refunds.Select(r => new BookingRefundResponse(r.Id, r.Amount, r.CurrencyCode, r.Status, r.RequestedAtUtc, r.CompletedAtUtc)).ToList());
}

public sealed record BookingPaymentResponse(
    Guid Id,
    string Provider,
    PaymentStatus Status,
    decimal Amount,
    decimal RefundedAmount,
    string CurrencyCode,
    string? FailureMessage,
    DateTimeOffset CreatedAtUtc);

public sealed record BookingRefundResponse(Guid Id, decimal Amount, string CurrencyCode, RefundStatus Status, DateTimeOffset RequestedAtUtc, DateTimeOffset? CompletedAtUtc);

public sealed class BookingRequest
{
    public Guid BookingId { get; set; }
}

public sealed class CancelBookingRequest
{
    public Guid BookingId { get; set; }

    /// <summary>Optional, up to 500 characters.</summary>
    public string? Reason { get; set; }
}

/// <summary>My bookings (FR-BKG-10).</summary>
public sealed class ListMyBookingsEndpoint : Endpoint<ListMyBookingsRequest, PageResponse<BookingSummaryResponse>>
{
    private readonly IBookingService _bookings;
    private readonly ICurrentUser _currentUser;

    public ListMyBookingsEndpoint(IBookingService bookings, ICurrentUser currentUser)
    {
        _bookings = bookings;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/bookings");
        Version(1);
        Description(b => b.WithTags("Bookings"));
        Summary(s =>
        {
            s.Summary = "List my bookings, newest first.";
            s.Description = $"Paged: page, pageSize (max {PageRequest.MaxPageSize}). expiresAtUtc is set while a booking waits for payment.";
        });
    }

    public override async Task HandleAsync(ListMyBookingsRequest req, CancellationToken ct)
    {
        var page = await _bookings.ListMineAsync(_currentUser.RequireUserId(), new PageRequest(req.Page, req.PageSize), ct);
        await Send.OkAsync(PageResponse.From(page, BookingSummaryResponse.From), ct);
    }
}

/// <summary>One of my bookings (FR-BKG-10/11).</summary>
public sealed class GetMyBookingEndpoint : Endpoint<BookingRequest, BookingDetailResponse>
{
    private readonly IBookingService _bookings;
    private readonly ICurrentUser _currentUser;

    public GetMyBookingEndpoint(IBookingService bookings, ICurrentUser currentUser)
    {
        _bookings = bookings;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/bookings/{bookingId:guid}");
        Version(1);
        Description(b => b.WithTags("Bookings").ProducesProblemDetails(StatusCodes.Status404NotFound));
        Summary(s =>
        {
            s.Summary = "Get one of my bookings.";
            s.Description =
                "Lines, attendees and their answers, the event, the cancellation policy the booking was made under " +
                "(canCancelNow, cancelUntilUtc) and the status history. Online join details appear once the booking is " +
                "confirmed. Another person's booking is 404.";
        });
    }

    public override async Task HandleAsync(BookingRequest req, CancellationToken ct) =>
        await Send.OkAsync(BookingDetailResponse.From(await _bookings.GetMineAsync(_currentUser.RequireUserId(), req.BookingId, ct)), ct);
}

/// <summary>Cancel one of my bookings (FR-BKG-16).</summary>
public sealed class CancelMyBookingEndpoint : Endpoint<CancelBookingRequest, BookingDetailResponse>
{
    private readonly IBookingCancellationService _cancellations;
    private readonly ICurrentUser _currentUser;

    public CancelMyBookingEndpoint(IBookingCancellationService cancellations, ICurrentUser currentUser)
    {
        _cancellations = cancellations;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Post("/bookings/{bookingId:guid}/cancel");
        Version(1);
        Description(b => b
            .WithTags("Bookings")
            .ProducesProblemDetails(StatusCodes.Status404NotFound)
            .ProducesProblemDetails(StatusCodes.Status409Conflict)
            .ProducesProblemDetails(StatusCodes.Status422UnprocessableEntity));
        Summary(s =>
        {
            s.Summary = "Cancel one of my bookings.";
            s.Description =
                "Before payment: always. Once confirmed: as the booking's policy allows, else 422 BOOKING_NOT_CANCELLABLE. " +
                "Places go back on sale when the policy says so. Already cancelled or expired: 409 INVALID_STATUS_TRANSITION. " +
                "Changed meanwhile (e.g. just paid): 409 STALE_VERSION. A paid booking is refunded the policy's percentage of what " +
                "was paid (rounded down); the refund is sent to the payment provider and shows on GET /payments/{id}/refunds.";
        });
    }

    public override async Task HandleAsync(CancelBookingRequest req, CancellationToken ct) =>
        await Send.OkAsync(BookingDetailResponse.From(
            await _cancellations.CancelMineAsync(_currentUser.RequireUserId(), req.BookingId, req.Reason, ct)), ct);
}
