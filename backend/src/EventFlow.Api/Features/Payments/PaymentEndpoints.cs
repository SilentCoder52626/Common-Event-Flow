using EventFlow.Api.Infrastructure.RateLimiting;
using EventFlow.Application.Common;
using EventFlow.Application.Payments;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Payments;
using EventFlow.Infrastructure.Payments;
using EventFlow.Infrastructure.Persistence;
using FastEndpoints;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.Api.Features.Payments;

public sealed record PaymentMethodResponse(string Code, string Name, bool IsSimulated);

public sealed record PaymentRedirectResponse(Uri Url, string Method, IReadOnlyDictionary<string, string> Fields);

public sealed record PaymentResponse(
    Guid Id,
    Guid BookingId,
    string BookingNumber,
    BookingStatus BookingStatus,
    string Provider,
    bool IsSimulated,
    string Reference,
    PaymentStatus Status,
    decimal Amount,
    string CurrencyCode,
    string? FailureMessage,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? VerifiedAtUtc,
    PaymentRedirectResponse? Redirect)
{
    public static PaymentResponse From(PaymentView v) => new(
        v.Id, v.BookingId, v.BookingNumber, v.BookingStatus, v.Provider, v.IsSimulated, v.Reference, v.Status, v.Amount, v.CurrencyCode,
        v.FailureMessage, v.CreatedAtUtc, v.VerifiedAtUtc,
        v.Redirect is { } r ? new PaymentRedirectResponse(r.Url, r.Method, r.Fields) : null);
}

/// <summary>Public: how people can pay here.</summary>
public sealed class ListPaymentMethodsEndpoint : EndpointWithoutRequest<IReadOnlyList<PaymentMethodResponse>>
{
    private readonly IPaymentService _payments;

    public ListPaymentMethodsEndpoint(IPaymentService payments) => _payments = payments;

    public override void Configure()
    {
        Get("/payments/methods");
        Version(1);
        AllowAnonymous();
        Description(b => b.WithTags("Payments"));
        Summary(s =>
        {
            s.Summary = "Payment methods on offer.";
            s.Description = "isSimulated methods take test money only and are never offered in production.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct) =>
        await Send.OkAsync(_payments.Methods().Select(m => new PaymentMethodResponse(m.Code, m.Name, m.IsSimulated)).ToList(), ct);
}

public sealed class StartPaymentRequest
{
    public Guid BookingId { get; set; }

    /// <summary>A code from GET /payments/methods, e.g. "khalti".</summary>
    public string? Provider { get; set; }

    public string? IdempotencyKey { get; set; }

    [FromHeader("Idempotency-Key", isRequired: false)]
    public string? IdempotencyKeyHeader { get; set; }

    public string? Key()
    {
        var header = IdempotencyKeyHeader?.Trim();
        var body = IdempotencyKey?.Trim();
        if (!string.IsNullOrEmpty(header) && !string.IsNullOrEmpty(body) && header != body)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "Send one idempotency key.", ErrorType.Validation,
                new Dictionary<string, string[]> { ["idempotencyKey"] = ["The header and the body carry different keys."] });
        }
        return string.IsNullOrEmpty(header) ? body : header;
    }
}

/// <summary>Start paying for one of my bookings (FR-PAY-05).</summary>
public sealed class StartPaymentEndpoint : Endpoint<StartPaymentRequest, PaymentResponse>
{
    private readonly IPaymentService _payments;
    private readonly ICurrentUser _currentUser;

    public StartPaymentEndpoint(IPaymentService payments, ICurrentUser currentUser)
    {
        _payments = payments;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Post("/bookings/{bookingId:guid}/payments");
        Version(1);
        Options(x => x.RequireRateLimiting(RateLimitPolicies.Bookings));
        Description(b => b
            .WithTags("Payments")
            .ProducesProblemDetails(StatusCodes.Status404NotFound)
            .ProducesProblemDetails(StatusCodes.Status409Conflict)
            .ProducesProblemDetails(StatusCodes.Status422UnprocessableEntity));
        Summary(s =>
        {
            s.Summary = "Start paying for one of my bookings.";
            s.Description =
                "Body: provider (a code from GET /payments/methods). Send a new idempotency key per click (header " +
                "Idempotency-Key or body) and the same one to retry: it returns the same payment and destination. The amount " +
                "is the booking's total. Then send the payer to redirect (open url, or post fields to it when method is POST). " +
                "When they come back, call POST /payments/{id}/verify. Switching provider abandons the unpaid earlier payment. " +
                "422 PAYMENT_NOT_ALLOWED when the booking is free, already paid or past its deadline; 422 " +
                "PAYMENT_PROVIDER_UNAVAILABLE for a method that is off.";
        });
    }

    public override async Task HandleAsync(StartPaymentRequest req, CancellationToken ct) =>
        await Send.OkAsync(PaymentResponse.From(
            await _payments.StartAsync(_currentUser.RequireUserId(), req.BookingId, req.Provider ?? string.Empty, req.Key(), ct)), ct);
}

public sealed class PaymentRequest
{
    public Guid PaymentId { get; set; }
}

public sealed class GetPaymentEndpoint : Endpoint<PaymentRequest, PaymentResponse>
{
    private readonly IPaymentService _payments;
    private readonly ICurrentUser _currentUser;

    public GetPaymentEndpoint(IPaymentService payments, ICurrentUser currentUser)
    {
        _payments = payments;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/payments/{paymentId:guid}");
        Version(1);
        Description(b => b.WithTags("Payments").ProducesProblemDetails(StatusCodes.Status404NotFound));
        Summary(s => s.Summary = "Get one of my payments. Another person's is 404.");
    }

    public override async Task HandleAsync(PaymentRequest req, CancellationToken ct) =>
        await Send.OkAsync(PaymentResponse.From(await _payments.GetMineAsync(_currentUser.RequireUserId(), req.PaymentId, ct)), ct);
}

/// <summary>Ask the provider what happened, and apply it (FR-PAY-06).</summary>
public sealed class VerifyPaymentEndpoint : Endpoint<PaymentRequest, PaymentResponse>
{
    private readonly IPaymentService _payments;
    private readonly ICurrentUser _currentUser;

    public VerifyPaymentEndpoint(IPaymentService payments, ICurrentUser currentUser)
    {
        _payments = payments;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Post("/payments/{paymentId:guid}/verify");
        Version(1);
        Description(b => b.WithTags("Payments").ProducesProblemDetails(StatusCodes.Status404NotFound));
        Summary(s =>
        {
            s.Summary = "Check a payment with its provider.";
            s.Description =
                "Call when the payer returns from the provider. The server asks the provider directly; what the browser says " +
                "is never trusted. The booking is confirmed only when the full amount is verified. Safe to repeat.";
        });
    }

    public override async Task HandleAsync(PaymentRequest req, CancellationToken ct) =>
        await Send.OkAsync(PaymentResponse.From(await _payments.VerifyMineAsync(_currentUser.RequireUserId(), req.PaymentId, ct)), ct);
}

// ---- The simulated gateway (test money; only while the simulated provider is on) --------------------

public sealed class SimulatedSessionRequest
{
    public string Reference { get; set; } = string.Empty;
}

public sealed record SimulatedSessionResponse(string Reference, string BookingNumber, decimal Amount, string CurrencyCode, string Status);

public sealed class CompleteSimulatedRequest
{
    public string Reference { get; set; } = string.Empty;

    /// <summary>Pay, Fail or Cancel.</summary>
    public SimulatedChoice Choice { get; set; }

    /// <summary>For testing: make the gateway report a different amount than was due.</summary>
    public decimal? PaidAmount { get; set; }
}

public sealed record CompleteSimulatedResponse(Uri ReturnUrl);

/// <summary>Shared check: the simulated provider is on, and the reference is one of the caller's payments.</summary>
internal static class SimulatedGatewayAccess
{
    public static async Task EnsureAsync(IPaymentProviderRegistry providers, AppDbContext db, Guid userId, string reference, CancellationToken ct)
    {
        providers.Get(SimulatedPaymentProvider.ProviderCode); // PAYMENT_PROVIDER_UNAVAILABLE when off (always in production)
        var mine = await (from p in db.Payments
                          join b in db.Bookings on p.BookingId equals b.Id
                          where p.MerchantReference == reference && p.Provider == SimulatedPaymentProvider.ProviderCode && b.UserId == userId
                          select p.Id).AnyAsync(ct);
        if (!mine)
        {
            throw new DomainException(ErrorCodes.NotFound, "No simulated payment with this reference.", ErrorType.NotFound);
        }
    }
}

public sealed class GetSimulatedSessionEndpoint : Endpoint<SimulatedSessionRequest, SimulatedSessionResponse>
{
    private readonly ISimulatedGateway _gateway;
    private readonly IPaymentProviderRegistry _providers;
    private readonly AppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public GetSimulatedSessionEndpoint(ISimulatedGateway gateway, IPaymentProviderRegistry providers, AppDbContext db, ICurrentUser currentUser)
    {
        _gateway = gateway;
        _providers = providers;
        _db = db;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/payments/simulated/{reference}");
        Version(1);
        Description(b => b.WithTags("Payments (simulated)").ProducesProblemDetails(StatusCodes.Status404NotFound));
        Summary(s => s.Summary = "The simulated gateway's page data (test money; the payer's own payments only).");
    }

    public override async Task HandleAsync(SimulatedSessionRequest req, CancellationToken ct)
    {
        await SimulatedGatewayAccess.EnsureAsync(_providers, _db, _currentUser.RequireUserId(), req.Reference, ct);
        var session = await _gateway.GetAsync(req.Reference, ct)
            ?? throw new DomainException(ErrorCodes.NotFound, "No simulated payment with this reference.", ErrorType.NotFound);
        await Send.OkAsync(new SimulatedSessionResponse(session.MerchantReference, session.BookingNumber, session.Amount, session.CurrencyCode, session.Status), ct);
    }
}

public sealed class CompleteSimulatedPaymentEndpoint : Endpoint<CompleteSimulatedRequest, CompleteSimulatedResponse>
{
    private readonly ISimulatedGateway _gateway;
    private readonly IPaymentProviderRegistry _providers;
    private readonly AppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public CompleteSimulatedPaymentEndpoint(ISimulatedGateway gateway, IPaymentProviderRegistry providers, AppDbContext db, ICurrentUser currentUser)
    {
        _gateway = gateway;
        _providers = providers;
        _db = db;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Post("/payments/simulated/{reference}/complete");
        Version(1);
        Description(b => b.WithTags("Payments (simulated)").ProducesProblemDetails(StatusCodes.Status404NotFound));
        Summary(s =>
        {
            s.Summary = "Pay, fail or cancel on the simulated gateway (test money).";
            s.Description =
                "Plays the provider's side only and returns where the gateway sends the payer back. Nothing changes on the " +
                "platform until POST /payments/{id}/verify asks the gateway, as with a real provider.";
        });
    }

    public override async Task HandleAsync(CompleteSimulatedRequest req, CancellationToken ct)
    {
        await SimulatedGatewayAccess.EnsureAsync(_providers, _db, _currentUser.RequireUserId(), req.Reference, ct);
        var back = await _gateway.CompleteAsync(req.Reference, req.Choice, req.PaidAmount, ct);
        await Send.OkAsync(new CompleteSimulatedResponse(back), ct);
    }
}
