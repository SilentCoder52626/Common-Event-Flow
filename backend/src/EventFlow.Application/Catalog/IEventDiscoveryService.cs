using EventFlow.Application.Common;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;

namespace EventFlow.Application.Catalog;

/// <summary>Public event search (FR-DIS): published events only, soonest first.</summary>
public interface IEventDiscoveryService
{
    /// <summary>Throws VALIDATION_FAILED (fields named after the query parameters) for bad criteria.</summary>
    Task<PagedResult<EventCard>> SearchAsync(EventSearchCriteria criteria, PageRequest page, CancellationToken cancellationToken);

    /// <summary>
    /// The public page of an event (FR-DIS-05). Published, cancelled and completed events that were
    /// once published are shown; drafts, unpublished events and unknown slugs are all NOT_FOUND alike.
    /// </summary>
    Task<PublicEventView> GetBySlugAsync(string slug, CancellationToken cancellationToken);

    /// <summary>
    /// An organizer's public events (FR-DIS-09): upcoming ones soonest first, or past ones most
    /// recent first. NOT_FOUND when the organizer's profile is not public.
    /// </summary>
    Task<PagedResult<EventCard>> ListOrganizerEventsAsync(
        Guid organizerId, OrganizerEventsPeriod period, PageRequest page, CancellationToken cancellationToken);

    /// <summary>The attendee form a booking must fill in. NOT_FOUND unless the event is published.</summary>
    Task<PublicAttendeeFormView> GetAttendeeFormAsync(Guid eventId, CancellationToken cancellationToken);

    /// <summary>A short home-page list (FR-DIS-08) of at most <paramref name="limit"/> events (1 to <see cref="EventListings.MaxLimit"/>).</summary>
    Task<IReadOnlyList<EventCard>> ListAsync(EventListing listing, int limit, CancellationToken cancellationToken);
}

/// <summary>The home-page lists. Every one holds published events only.</summary>
public enum EventListing
{
    /// <summary>Administrators' picks that have not ended, newest pick first.</summary>
    Featured,

    /// <summary>Events that have not started yet, soonest first.</summary>
    Upcoming,

    /// <summary>Events not yet over with confirmed bookings, most booked first.</summary>
    Popular,
}

public static class EventListings
{
    public const int DefaultLimit = 8;
    public const int MaxLimit = 24;
}

public enum OrganizerEventsPeriod
{
    /// <summary>Published events that have not ended yet.</summary>
    Upcoming,

    /// <summary>Published or completed events that have ended.</summary>
    Past,
}

public enum PriceFilter
{
    Any,

    /// <summary>The cheapest public ticket or slot costs nothing.</summary>
    Free,

    /// <summary>Every public ticket or slot has a price.</summary>
    Paid,
}

/// <summary>
/// Search filters; every one is optional. Text comparisons ignore case. OrganizerId is the
/// organizer's public profile id (never a user id).
/// </summary>
public sealed record EventSearchCriteria(
    string? Text = null,
    string? CategorySlug = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    string? City = null,
    string? CountryCode = null,
    IReadOnlyCollection<EventMode>? Modes = null,
    PriceFilter Price = PriceFilter.Any,
    bool AvailableOnly = false,
    Guid? OrganizerId = null)
{
    public const int TextMaxLength = 100;
    public const int CityMaxLength = 100;

    /// <summary>Trimmed, upper-cased where it matters, and checked. Throws VALIDATION_FAILED.</summary>
    public EventSearchCriteria Normalize()
    {
        var errors = new Dictionary<string, string[]>();
        static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        var text = Clean(Text);
        if (text?.Length > TextMaxLength)
        {
            errors["q"] = [$"Search for at most {TextMaxLength} characters."];
        }
        var city = Clean(City);
        if (city?.Length > CityMaxLength)
        {
            errors["city"] = [$"At most {CityMaxLength} characters."];
        }
        var country = Clean(CountryCode)?.ToUpperInvariant();
        if (country is not null && (country.Length != 2 || !country.All(char.IsAsciiLetterUpper)))
        {
            errors["country"] = ["Use a two-letter country code, e.g. NP."];
        }
        if (From is { } from && To is { } to && to <= from)
        {
            errors["to"] = ["Must be after 'from'."];
        }
        if (Modes?.Any(m => !Enum.IsDefined(m)) == true)
        {
            errors["mode"] = ["Use Physical, Online or Hybrid."];
        }
        if (!Enum.IsDefined(Price))
        {
            errors["price"] = ["Use free or paid."];
        }
        if (errors.Count > 0)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The search has invalid filters.", ErrorType.Validation, errors);
        }

        return this with
        {
            Text = text,
            CategorySlug = Clean(CategorySlug)?.ToLowerInvariant(),
            City = city,
            CountryCode = country,
            Modes = Modes is { Count: > 0 } ? Modes.Distinct().ToList() : null,
        };
    }
}

/// <summary>
/// One event in search results: what a listing card shows. Public data only. FromPrice is the
/// cheapest public ticket or slot (null when none is set up). HasAvailability says something can be
/// booked right now; the event's availability endpoint has the exact, live answer.
/// </summary>
public sealed record EventCard(
    Guid Id,
    string Slug,
    string Title,
    string? Summary,
    CategoryRef Category,
    EventFormat Format,
    EventMode Mode,
    string TimeZoneId,
    EventInstant StartsAt,
    EventInstant EndsAt,
    string? City,
    string? CountryCode,
    string? CoverImageUrl,
    decimal? FromPrice,
    string? CurrencyCode,
    bool HasAvailability,
    string? OrganizerName);
