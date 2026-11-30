using System.Globalization;
using System.Text.Json;
using EventFlow.Api.Infrastructure.RateLimiting;
using EventFlow.Application.Bookings;
using EventFlow.Application.Common;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Common.Errors;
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
