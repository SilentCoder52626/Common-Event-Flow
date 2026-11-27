using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using FastEndpoints;

namespace EventFlow.Api.Features.Events;

/// <summary>Query string of the public event search. Every filter is optional.</summary>
public sealed class SearchEventsRequest
{
    /// <summary>Words in the title or summary.</summary>
    public string? Q { get; set; }

    /// <summary>Category slug, e.g. "technology".</summary>
    public string? Category { get; set; }

    /// <summary>Events still running after this moment (ISO 8601 with offset; encode "+" as %2B). Default: now.</summary>
    public DateTimeOffset? From { get; set; }

    /// <summary>Events starting before this moment.</summary>
    public DateTimeOffset? To { get; set; }

    public string? City { get; set; }

    /// <summary>Two-letter country code, e.g. NP.</summary>
    public string? Country { get; set; }

    /// <summary>Comma-separated: Physical, Online, Hybrid.</summary>
    public string? Mode { get; set; }

    /// <summary>free or paid.</summary>
    public string? Price { get; set; }

    /// <summary>true: only events that can be booked right now.</summary>
    public bool? Available { get; set; }

    /// <summary>An organizer's public profile id.</summary>
    public Guid? Organizer { get; set; }

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;

    public EventSearchCriteria ToCriteria()
    {
        var errors = new Dictionary<string, string[]>();

        List<EventMode>? modes = null;
        if (!string.IsNullOrWhiteSpace(Mode))
        {
            modes = [];
            foreach (var part in Mode.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (Enum.TryParse<EventMode>(part, ignoreCase: true, out var mode) && Enum.IsDefined(mode))
                {
                    modes.Add(mode);
                }
                else
                {
                    errors["mode"] = ["Use Physical, Online or Hybrid (comma-separated)."];
                }
            }
        }

        var price = PriceFilter.Any;
        if (!string.IsNullOrWhiteSpace(Price))
        {
            price = Price.Trim().ToLowerInvariant() switch
            {
                "free" => PriceFilter.Free,
                "paid" => PriceFilter.Paid,
                _ => PriceFilter.Any,
            };
            if (price == PriceFilter.Any)
            {
                errors["price"] = ["Use free or paid."];
            }
        }

        var criteria = new EventSearchCriteria(Q, Category, From, To, City, Country, modes, price, Available ?? false, Organizer);
        try
        {
            criteria = criteria.Normalize();
        }
        catch (DomainException invalid) when (invalid.Code == ErrorCodes.ValidationFailed)
        {
            // Report every bad filter at once, not just the first kind found.
            foreach (var (field, messages) in invalid.Errors)
            {
                errors.TryAdd(field, messages);
            }
        }

        if (errors.Count > 0)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The search has invalid filters.", ErrorType.Validation, errors);
        }
        return criteria;
    }
}

public sealed record EventCardResponse(
    Guid Id,
    string Slug,
    string Title,
    string? Summary,
    CategoryRefResponse Category,
    EventFormat Format,
    EventMode Mode,
    string TimeZoneId,
    EventInstantResponse StartsAt,
    EventInstantResponse EndsAt,
    string? City,
    string? CountryCode,
    string? CoverImageUrl,
    decimal? FromPrice,
    string? CurrencyCode,
    bool HasAvailability,
    string? OrganizerName)
{
    public static EventCardResponse From(EventCard c) => new(
        c.Id, c.Slug, c.Title, c.Summary, new CategoryRefResponse(c.Category.Id, c.Category.Name, c.Category.Slug),
        c.Format, c.Mode, c.TimeZoneId, EventInstantResponse.From(c.StartsAt), EventInstantResponse.From(c.EndsAt),
        c.City, c.CountryCode, c.CoverImageUrl, c.FromPrice, c.CurrencyCode, c.HasAvailability, c.OrganizerName);
}

/// <summary>Public: find events.</summary>
public sealed class SearchEventsEndpoint : Endpoint<SearchEventsRequest, PageResponse<EventCardResponse>>
{
    private readonly IEventDiscoveryService _discovery;

    public SearchEventsEndpoint(IEventDiscoveryService discovery) => _discovery = discovery;

    public override void Configure()
    {
        Get("/events");
        Version(1);
        AllowAnonymous();
        Description(b => b.WithTags("Events").ProducesProblemDetails(StatusCodes.Status400BadRequest));
        Summary(s =>
        {
            s.Summary = "Search published events, soonest first.";
            s.Description =
                "No sign-in needed. Filters: q (title or summary), category (slug), from/to (events overlapping the " +
                "range; default: not yet ended), city, country, mode (comma-separated), price (free|paid, by the " +
                "cheapest public ticket or slot), available=true (bookable now), organizer (public profile id). Paged: page, pageSize (max " +
                $"{PageRequest.MaxPageSize}). hasAvailability is indicative; GET /events/{{id}}/availability is exact.";
        });
    }

    public override async Task HandleAsync(SearchEventsRequest req, CancellationToken ct)
    {
        var page = await _discovery.SearchAsync(req.ToCriteria(), new PageRequest(req.Page, req.PageSize), ct);
        await Send.OkAsync(PageResponse.From(page, EventCardResponse.From), ct);
    }
}
