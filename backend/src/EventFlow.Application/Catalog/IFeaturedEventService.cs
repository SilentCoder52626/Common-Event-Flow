using EventFlow.Domain.Catalog;

namespace EventFlow.Application.Catalog;

/// <summary>Administrators choose which events the "featured" list shows (FR-DIS-08). Failures throw DomainException.</summary>
public interface IFeaturedEventService
{
    /// <summary>Every pick, newest first, including ones not listed right now (e.g. unpublished or over).</summary>
    Task<IReadOnlyList<FeaturedEventView>> ListAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Features a published event that has not ended. Featuring one that already is returns the
    /// existing pick unchanged. EVENT_NOT_FEATURABLE otherwise; NOT_FOUND for unknown events.
    /// </summary>
    Task<FeaturedEventView> FeatureAsync(Guid eventId, Guid adminUserId, CancellationToken cancellationToken);

    /// <summary>Removes the pick. Returns false when the event was not featured.</summary>
    Task<bool> UnfeatureAsync(Guid eventId, CancellationToken cancellationToken);
}

/// <summary>A pick as administrators see it. IsListed: shown in the public list right now.</summary>
public sealed record FeaturedEventView(
    Guid EventId,
    string Slug,
    string Title,
    EventStatus Status,
    EventInstant StartsAt,
    DateTimeOffset FeaturedAtUtc,
    bool IsListed);
