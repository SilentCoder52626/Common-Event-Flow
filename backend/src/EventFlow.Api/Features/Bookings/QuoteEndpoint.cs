using EventFlow.Application.Bookings;
using EventFlow.Application.Common;
using EventFlow.Domain.Bookings;
using FastEndpoints;

namespace EventFlow.Api.Features.Bookings;

/// <summary>
/// What to price. There is intentionally no price, fee or total field: anything like that sent by
/// a client is ignored, and amounts always come from the server (FR-BKG-15).
/// </summary>
public sealed class QuoteRequest
{
    public Guid EventId { get; set; }

    public List<QuoteLineRequest>? Lines { get; set; }

    public IReadOnlyList<SelectedLine> ToSelection() =>
        (Lines ?? []).Select(l => new SelectedLine(l.TicketTypeId, l.EventSlotId, l.Quantity)).ToList();
}

/// <summary>A ticket, a time slot, or both (events with tickets and slots), and how many places.</summary>
public sealed class QuoteLineRequest
{
    public Guid? TicketTypeId { get; set; }
    public Guid? EventSlotId { get; set; }
    public int Quantity { get; set; }
}

public sealed record QuoteLineResponse(
    Guid? TicketTypeId, Guid? EventSlotId, string Description, decimal UnitPrice, int Quantity, decimal LineTotal);

public sealed record QuoteDiscountResponse(decimal Amount, string Description);

public sealed record QuoteResponse(
    string CurrencyCode,
    IReadOnlyList<QuoteLineResponse> Lines,
    decimal Subtotal,
    QuoteDiscountResponse? Discount,
    decimal FeeAmount,
    decimal TaxAmount,
    decimal TotalAmount,
    bool PaymentRequired)
{
    public static QuoteResponse From(PriceQuote q) => new(
        q.CurrencyCode,
        q.Lines.Select(l => new QuoteLineResponse(l.TicketTypeId, l.EventSlotId, l.Description, l.UnitPrice, l.Quantity, l.LineTotal)).ToList(),
        q.Subtotal,
        q.DiscountAmount > 0m ? new QuoteDiscountResponse(q.DiscountAmount, q.DiscountDescription ?? "Discount") : null,
        q.FeeAmount,
        q.TaxAmount,
        q.TotalAmount,
        q.PaymentRequired);
}

/// <summary>Public: the order summary for a selection, before booking (FR-BKG-03).</summary>
public sealed class QuoteEndpoint : Endpoint<QuoteRequest, QuoteResponse>
{
    private readonly IBookingPricingService _pricing;
    private readonly ICurrentUser _currentUser;

    public QuoteEndpoint(IBookingPricingService pricing, ICurrentUser currentUser)
    {
        _pricing = pricing;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Post("/events/{eventId:guid}/quote");
        Version(1);
        AllowAnonymous();
        Description(b => b
            .WithTags("Bookings")
            .ProducesProblemDetails(StatusCodes.Status400BadRequest)
            .ProducesProblemDetails(StatusCodes.Status404NotFound));
        Summary(s =>
        {
            s.Summary = "Price a selection before booking.";
            s.Description =
                "No sign-in needed. Each line is a ticket (ticket events), a time slot (slot events) or a ticket with a " +
                "slot (events with both), plus a quantity. Prices come from the event's own tickets and slots; any " +
                "price sent is ignored. Shows subtotal, discount, platform fee, tax and total in the event's currency. " +
                "It does not reserve anything or check that places are left; booking does.";
        });
    }

    public override async Task HandleAsync(QuoteRequest req, CancellationToken ct)
    {
        var quote = await _pricing.QuoteAsync(req.EventId, req.ToSelection(), _currentUser.UserId, ct);
        await Send.OkAsync(QuoteResponse.From(quote), ct);
    }
}
