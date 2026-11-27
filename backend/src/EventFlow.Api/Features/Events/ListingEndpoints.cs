using EventFlow.Application.Catalog;
using FastEndpoints;

namespace EventFlow.Api.Features.Events;

public sealed class ListingRequest
{
    /// <summary>How many events, 1 to 24 (default 8).</summary>
    public int Limit { get; set; } = EventListings.DefaultLimit;
}

public sealed record EventListResponse(IReadOnlyList<EventCardResponse> Items)
{
    public static EventListResponse From(IReadOnlyList<EventCard> cards) => new(cards.Select(EventCardResponse.From).ToList());
}

/// <summary>Shared by the home-page lists: same request, same cards, different order.</summary>
public abstract class ListingEndpoint : Endpoint<ListingRequest, EventListResponse>
{
    private readonly IEventDiscoveryService _discovery;

    protected ListingEndpoint(IEventDiscoveryService discovery) => _discovery = discovery;

    protected abstract EventListing Listing { get; }

    protected void ConfigureListing(string route, string summary, string order)
    {
        Get(route);
        Version(1);
        AllowAnonymous();
        Description(b => b.WithTags("Events"));
        Summary(s =>
        {
            s.Summary = summary;
            s.Description =
                $"No sign-in needed. {order} limit: 1 to {EventListings.MaxLimit} (default {EventListings.DefaultLimit}; " +
                "out-of-range values are clamped). Same cards as GET /events. Cached briefly; hasAvailability is indicative.";
        });
    }

    public override async Task HandleAsync(ListingRequest req, CancellationToken ct) =>
        await Send.OkAsync(EventListResponse.From(await _discovery.ListAsync(Listing, req.Limit, ct)), ct);
}

public sealed class FeaturedEventsEndpoint : ListingEndpoint
{
    public FeaturedEventsEndpoint(IEventDiscoveryService discovery) : base(discovery)
    {
    }

    protected override EventListing Listing => EventListing.Featured;

    public override void Configure() => ConfigureListing(
        "/events/featured", "Events picked by the platform.", "Published events administrators featured, not yet over, newest pick first.");
}

public sealed class UpcomingEventsEndpoint : ListingEndpoint
{
    public UpcomingEventsEndpoint(IEventDiscoveryService discovery) : base(discovery)
    {
    }

    protected override EventListing Listing => EventListing.Upcoming;

    public override void Configure() => ConfigureListing(
        "/events/upcoming", "Events starting soon.", "Published events that have not started, soonest first.");
}

public sealed class PopularEventsEndpoint : ListingEndpoint
{
    public PopularEventsEndpoint(IEventDiscoveryService discovery) : base(discovery)
    {
    }

    protected override EventListing Listing => EventListing.Popular;

    public override void Configure() => ConfigureListing(
        "/events/popular", "Most-booked events.", "Published events not yet over with confirmed bookings, most booked first.");
}
