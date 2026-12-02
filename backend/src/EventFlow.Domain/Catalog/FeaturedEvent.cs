using EventFlow.Domain.Common.Errors;

namespace EventFlow.Domain.Catalog;

/// <summary>
/// An administrator's pick for the "featured" list (FR-DIS-08). Kept apart from <see cref="Event"/>
/// so curating never changes the organizer's editable version. An event appears in the list only
/// while it is published and not over; the pick itself stays until an administrator removes it.
/// </summary>
public sealed class FeaturedEvent
{
    private FeaturedEvent()
    {
    }

    public Guid EventId { get; private set; }

    public DateTimeOffset FeaturedAtUtc { get; private set; }

    public Guid FeaturedByUserId { get; private set; }

    /// <summary>Only a published, unmoderated event that has not ended can be featured.</summary>
    public static FeaturedEvent Create(Event evt, Guid adminUserId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(evt);

        if (evt.Status != EventStatus.Published || evt.PublishedAtUtc is null)
        {
            throw new DomainException(
                ErrorCodes.EventNotFeaturable, "Only published events can be featured.", ErrorType.Conflict);
        }
        if (evt.Moderation != EventModeration.None)
        {
            throw new DomainException(
                ErrorCodes.EventNotFeaturable, "An administrator has hidden or suspended this event.", ErrorType.Conflict);
        }
        if (evt.EndsAtUtc <= now)
        {
            throw new DomainException(
                ErrorCodes.EventNotFeaturable, "The event is already over.", ErrorType.Conflict);
        }

        return new FeaturedEvent { EventId = evt.Id, FeaturedAtUtc = now, FeaturedByUserId = adminUserId };
    }
}
