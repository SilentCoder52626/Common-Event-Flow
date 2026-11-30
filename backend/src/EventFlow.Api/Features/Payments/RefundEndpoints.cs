using EventFlow.Api.Features.Bookings;
using EventFlow.Api.Features.Events;
using EventFlow.Api.Infrastructure.Authorization;
using EventFlow.Application.Bookings;
using EventFlow.Application.Common;
using EventFlow.Application.Payments;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Payments;
using FastEndpoints;

namespace EventFlow.Api.Features.Payments;

public sealed record RefundResponse(
    Guid Id,
    Guid PaymentId,
    Guid BookingId,
    decimal Amount,
    string CurrencyCode,
    string Reason,
    BookingActor RequestedBy,
    RefundStatus Status,
    string? ProviderReference,
    string? FailureMessage,
    DateTimeOffset RequestedAtUtc,
    DateTimeOffset? CompletedAtUtc)
{
    public static RefundResponse From(RefundView r) => new(
        r.Id, r.PaymentId, r.BookingId, r.Amount, r.CurrencyCode, r.Reason, r.RequestedBy, r.Status, r.ProviderRefundReference,
        r.FailureMessage, r.RequestedAtUtc, r.CompletedAtUtc);
}

public sealed class RequestRefundRequest
{
    public Guid PaymentId { get; set; }

    /// <summary>Omit to refund everything not yet refunded.</summary>
    public decimal? Amount { get; set; }

    /// <summary>Required, up to 500 characters.</summary>
    public string Reason { get; set; } = string.Empty;
}

public sealed class PaymentIdRequest
{
    public Guid PaymentId { get; set; }
}

internal static class RefundDocs
{
    public const string Request =
        "Refunds all (amount omitted) or part of what has not been refunded yet; partial refunds add up to at most the amount " +
        "paid. Sent to the payment provider at once; status Pending/Processing until the provider finishes (eSewa: once eSewa " +
        "has refunded it on request), then Succeeded or Failed. 400 REFUND_NOT_ALLOWED: amount out of range (errors.amount says " +
        "the most allowed); 400 VALIDATION_FAILED: no reason; 409 REFUND_NOT_ALLOWED: nothing paid to refund, or a refund is " +
        "already in progress; 409 STALE_VERSION: the payment changed meanwhile.";
}

/// <summary>The event's organizer refunds a payment (FR-PAY-13, PRD §15.7).</summary>
public sealed class RequestRefundEndpoint : Endpoint<RequestRefundRequest, RefundResponse>
{
    private readonly IRefundManagementService _refunds;
    private readonly ICurrentUser _currentUser;

    public RequestRefundEndpoint(IRefundManagementService refunds, ICurrentUser currentUser)
    {
        _refunds = refunds;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Post("/payments/{paymentId:guid}/refunds");
        Version(1);
        Description(b => b
            .WithTags("Payments")
            .ProducesProblemDetails(StatusCodes.Status400BadRequest)
            .ProducesProblemDetails(StatusCodes.Status403Forbidden)
            .ProducesProblemDetails(StatusCodes.Status404NotFound)
            .ProducesProblemDetails(StatusCodes.Status409Conflict));
        Summary(s =>
        {
            s.Summary = "Refund a payment for one of my events.";
            s.Description = RefundDocs.Request + " Payments awaiting reconciliation are for administrators.";
        });
    }

    public override async Task HandleAsync(RequestRefundRequest req, CancellationToken ct) =>
        await Send.OkAsync(RefundResponse.From(await _refunds.RequestAsync(
            new RefundRequester(_currentUser.RequireUserId(), AsAdministrator: false), req.PaymentId, req.Amount, req.Reason, ct)), ct);
}

/// <summary>An administrator refunds any payment, including one awaiting reconciliation.</summary>
public sealed class AdminRequestRefundEndpoint : Endpoint<RequestRefundRequest, RefundResponse>
{
    private readonly IRefundManagementService _refunds;
    private readonly ICurrentUser _currentUser;

    public AdminRequestRefundEndpoint(IRefundManagementService refunds, ICurrentUser currentUser)
    {
        _refunds = refunds;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Post("/admin/payments/{paymentId:guid}/refunds");
        Version(1);
        Policies(AuthorizationPolicies.Admin);
        Description(b => b
            .WithTags("Admin")
            .ProducesProblemDetails(StatusCodes.Status400BadRequest)
            .ProducesProblemDetails(StatusCodes.Status404NotFound)
            .ProducesProblemDetails(StatusCodes.Status409Conflict));
        Summary(s =>
        {
            s.Summary = "Refund any payment (administrators).";
            s.Description = RefundDocs.Request + " Also settles payments awaiting reconciliation by giving the money back.";
        });
    }

    public override async Task HandleAsync(RequestRefundRequest req, CancellationToken ct) =>
        await Send.OkAsync(RefundResponse.From(await _refunds.RequestAsync(
            new RefundRequester(_currentUser.RequireUserId(), AsAdministrator: true), req.PaymentId, req.Amount, req.Reason, ct)), ct);
}

/// <summary>A payment's refunds, for the payer or the event's organizer.</summary>
public sealed class ListRefundsEndpoint : Endpoint<PaymentIdRequest, IReadOnlyList<RefundResponse>>
{
    private readonly IRefundManagementService _refunds;
    private readonly ICurrentUser _currentUser;

    public ListRefundsEndpoint(IRefundManagementService refunds, ICurrentUser currentUser)
    {
        _refunds = refunds;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/payments/{paymentId:guid}/refunds");
        Version(1);
        Description(b => b.WithTags("Payments").ProducesProblemDetails(StatusCodes.Status403Forbidden).ProducesProblemDetails(StatusCodes.Status404NotFound));
        Summary(s => s.Summary = "Refunds of a payment, newest first (the payer or the event's organizer).");
    }

    public override async Task HandleAsync(PaymentIdRequest req, CancellationToken ct)
    {
        var refunds = await _refunds.ListAsync(new RefundRequester(_currentUser.RequireUserId(), AsAdministrator: false), req.PaymentId, ct);
        await Send.OkAsync(refunds.Select(RefundResponse.From).ToList(), ct);
    }
}

public sealed record EventPaymentResponse(
    Guid Id,
    Guid BookingId,
    string BookingNumber,
    BookingStatus BookingStatus,
    string BookerName,
    string Provider,
    string Reference,
    PaymentStatus Status,
    decimal Amount,
    decimal RefundedAmount,
    decimal Refundable,
    string CurrencyCode,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? VerifiedAtUtc)
{
    public static EventPaymentResponse From(EventPaymentView p) => new(
        p.Id, p.BookingId, p.BookingNumber, p.BookingStatus, p.BookerName, p.Provider, p.Reference, p.Status, p.Amount,
        p.RefundedAmount, p.Refundable, p.CurrencyCode, p.CreatedAtUtc, p.VerifiedAtUtc);
}

public sealed class ListEventPaymentsRequest
{
    public Guid EventId { get; set; }

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;
}

/// <summary>The payments for one of my events (PRD §15.7).</summary>
public sealed class ListEventPaymentsEndpoint : Endpoint<ListEventPaymentsRequest, PageResponse<EventPaymentResponse>>
{
    private readonly IRefundManagementService _refunds;
    private readonly ICurrentUser _currentUser;

    public ListEventPaymentsEndpoint(IRefundManagementService refunds, ICurrentUser currentUser)
    {
        _refunds = refunds;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/organizer/events/{eventId:guid}/payments");
        Version(1);
        Description(b => b.WithTags("Organizer events").ProducesProblemDetails(StatusCodes.Status403Forbidden));
        Summary(s =>
        {
            s.Summary = "Payments for one of my events, newest first.";
            s.Description = $"Paged: page, pageSize (max {PageRequest.MaxPageSize}). refundable is what can still be refunded.";
        });
    }

    public override async Task HandleAsync(ListEventPaymentsRequest req, CancellationToken ct)
    {
        var page = await _refunds.ListEventPaymentsAsync(_currentUser.RequireUserId(), req.EventId, new PageRequest(req.Page, req.PageSize), ct);
        await Send.OkAsync(PageResponse.From(page, EventPaymentResponse.From), ct);
    }
}

public sealed class OrganizerCancelBookingRequest
{
    public Guid EventId { get; set; }

    public Guid BookingId { get; set; }

    /// <summary>Required, up to 500 characters; shown to the attendee.</summary>
    public string Reason { get; set; } = string.Empty;
}

public sealed record OrganizerCancellationResponse(BookingResponse Booking, RefundResponse? Refund);

/// <summary>The organizer cancels a booking for one of their events (FR-BKG-17), refunding it in full.</summary>
public sealed class OrganizerCancelBookingEndpoint : Endpoint<OrganizerCancelBookingRequest, OrganizerCancellationResponse>
{
    private readonly IBookingCancellationService _cancellations;
    private readonly ICurrentUser _currentUser;

    public OrganizerCancelBookingEndpoint(IBookingCancellationService cancellations, ICurrentUser currentUser)
    {
        _cancellations = cancellations;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Post("/organizer/events/{eventId:guid}/bookings/{bookingId:guid}/cancel");
        Version(1);
        Description(b => b
            .WithTags("Organizer events")
            .ProducesProblemDetails(StatusCodes.Status400BadRequest)
            .ProducesProblemDetails(StatusCodes.Status403Forbidden)
            .ProducesProblemDetails(StatusCodes.Status404NotFound)
            .ProducesProblemDetails(StatusCodes.Status409Conflict)
            .ProducesProblemDetails(StatusCodes.Status422UnprocessableEntity));
        Summary(s =>
        {
            s.Summary = "Cancel a booking for one of my events, with a reason.";
            s.Description =
                "Confirmed bookings only if the event's policy lets organizers cancel (422 BOOKING_NOT_CANCELLABLE). Whatever was " +
                "paid and not yet refunded is refunded in full; places go back on sale when the policy says so. Already " +
                "cancelled or expired: 409 INVALID_STATUS_TRANSITION.";
        });
    }

    public override async Task HandleAsync(OrganizerCancelBookingRequest req, CancellationToken ct)
    {
        var result = await _cancellations.CancelForOrganizerAsync(_currentUser.RequireUserId(), req.EventId, req.BookingId, req.Reason, ct);
        await Send.OkAsync(new OrganizerCancellationResponse(
            BookingResponse.From(result.Booking), result.Refund is { } r ? RefundResponse.From(r) : null), ct);
    }
}
