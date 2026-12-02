using EventFlow.Api.Features.Events;
using EventFlow.Api.Infrastructure.Authorization;
using EventFlow.Application.Admin;
using EventFlow.Application.Common;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Payments;
using FastEndpoints;

namespace EventFlow.Api.Features.Admin;

// Read-only support views (FR-ADM-05). They return the application's view records as they are:
// those carry no secrets (no tokens, signatures or provider keys) by construction.

public sealed class ListAdminBookingsRequest
{
    /// <summary>A booking number, or part of the booker's name/email or the event's title.</summary>
    public string? Search { get; set; }

    public BookingStatus? Status { get; set; }

    public Guid? EventId { get; set; }

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;
}

public sealed class ListAdminBookingsEndpoint : Endpoint<ListAdminBookingsRequest, PageResponse<AdminBookingRow>>
{
    private readonly IAdminBookingService _bookings;

    public ListAdminBookingsEndpoint(IAdminBookingService bookings) => _bookings = bookings;

    public override void Configure()
    {
        Get("/admin/bookings");
        Version(1);
        Policies(AuthorizationPolicies.Admin);
        Description(b => b.WithTags("Admin"));
        Summary(s =>
        {
            s.Summary = "Find bookings.";
            s.Description =
                "search: a booking number in any spacing or case (EF-7K2M-9Q4X), or part of the booker's name/email or the " +
                $"event's title. status, eventId. Newest first; page, pageSize (max {PageRequest.MaxPageSize}).";
        });
    }

    public override async Task HandleAsync(ListAdminBookingsRequest req, CancellationToken ct)
    {
        var page = await _bookings.SearchAsync(new AdminBookingQuery(req.Search, req.Status, req.EventId), new PageRequest(req.Page, req.PageSize), ct);
        await Send.OkAsync(PageResponse.From(page, r => r), ct);
    }
}

public sealed class AdminBookingRequest
{
    public Guid BookingId { get; set; }
}

public sealed class GetAdminBookingEndpoint : Endpoint<AdminBookingRequest, AdminBookingDetail>
{
    private readonly IAdminBookingService _bookings;

    public GetAdminBookingEndpoint(IAdminBookingService bookings) => _bookings = bookings;

    public override void Configure()
    {
        Get("/admin/bookings/{bookingId:guid}");
        Version(1);
        Policies(AuthorizationPolicies.Admin);
        Description(b => b.WithTags("Admin").ProducesProblemDetails(StatusCodes.Status404NotFound));
        Summary(s =>
        {
            s.Summary = "One booking, everything about it.";
            s.Description = "Lines, attendees with their tickets and check-ins, status history, payments and refunds.";
        });
    }

    public override async Task HandleAsync(AdminBookingRequest req, CancellationToken ct) =>
        await Send.OkAsync(await _bookings.GetAsync(req.BookingId, ct), ct);
}

public sealed class ListAdminPaymentsRequest
{
    /// <summary>Our reference, the provider's transaction id, a booking number, or part of the payer's email.</summary>
    public string? Search { get; set; }

    public PaymentStatus? Status { get; set; }

    public string? Provider { get; set; }

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;
}

public sealed class ListAdminPaymentsEndpoint : Endpoint<ListAdminPaymentsRequest, PageResponse<AdminPaymentRow>>
{
    private readonly IAdminPaymentService _payments;

    public ListAdminPaymentsEndpoint(IAdminPaymentService payments) => _payments = payments;

    public override void Configure()
    {
        Get("/admin/payments");
        Version(1);
        Policies(AuthorizationPolicies.Admin);
        Description(b => b.WithTags("Admin"));
        Summary(s =>
        {
            s.Summary = "Find payments.";
            s.Description =
                "search: our payment reference or the provider's transaction id (exact), a booking number, or part of the payer's " +
                $"email. status, provider (e.g. esewa). Newest first; page, pageSize (max {PageRequest.MaxPageSize}).";
        });
    }

    public override async Task HandleAsync(ListAdminPaymentsRequest req, CancellationToken ct)
    {
        var page = await _payments.SearchAsync(new AdminPaymentQuery(req.Search, req.Status, req.Provider), new PageRequest(req.Page, req.PageSize), ct);
        await Send.OkAsync(PageResponse.From(page, r => r), ct);
    }
}

public sealed class AdminPaymentRequest
{
    public Guid PaymentId { get; set; }
}

public sealed class GetAdminPaymentEndpoint : Endpoint<AdminPaymentRequest, AdminPaymentDetail>
{
    private readonly IAdminPaymentService _payments;

    public GetAdminPaymentEndpoint(IAdminPaymentService payments) => _payments = payments;

    public override void Configure()
    {
        Get("/admin/payments/{paymentId:guid}");
        Version(1);
        Policies(AuthorizationPolicies.Admin);
        Description(b => b.WithTags("Admin").ProducesProblemDetails(StatusCodes.Status404NotFound));
        Summary(s =>
        {
            s.Summary = "One payment, with its attempts, callbacks and refunds.";
            s.Description = "No provider secrets or signed redirect fields. Refund it with POST /admin/payments/{paymentId}/refunds.";
        });
    }

    public override async Task HandleAsync(AdminPaymentRequest req, CancellationToken ct) =>
        await Send.OkAsync(await _payments.GetAsync(req.PaymentId, ct), ct);
}

/// <summary>The refund and reconciliation monitor.</summary>
public sealed class PaymentExceptionsEndpoint : EndpointWithoutRequest<PaymentExceptions>
{
    private readonly IAdminPaymentService _payments;

    public PaymentExceptionsEndpoint(IAdminPaymentService payments) => _payments = payments;

    public override void Configure()
    {
        Get("/admin/payments/exceptions");
        Version(1);
        Policies(AuthorizationPolicies.Admin);
        Description(b => b.WithTags("Admin"));
        Summary(s =>
        {
            s.Summary = "Payments and refunds that need attention.";
            s.Description =
                "needsDecision: reconciliation required (refund it, or settle with the provider). unsettled: still open an hour on, or " +
                "not verifiable. failedRefunds: refused by the provider and not settled since (request it again). slowRefunds: in " +
                $"flight for over three days. Oldest first, at most {PaymentExceptions.ListLimit} each.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct) => await Send.OkAsync(await _payments.ExceptionsAsync(ct), ct);
}
