using EventFlow.Domain.Common;

namespace EventFlow.Domain.Catalog;

public enum EventMediaKind
{
    /// <summary>The main image (at most one per event).</summary>
    Cover,

    /// <summary>Additional images shown on the event page.</summary>
    Gallery,
}

/// <summary>
/// An uploaded image of an event (FR-EVT-07). Kept apart from the event row, so adding a picture
/// does not change the event's version and cannot conflict with someone editing its details.
/// </summary>
public sealed class EventMedia : AuditableEntity
{
    private EventMedia()
    {
        // for EF Core
    }

    public EventMedia(Guid eventId, EventMediaKind kind, string storageKey, string contentType, int width, int height, long sizeBytes, int sortOrder)
    {
        EventId = eventId;
        Kind = kind;
        StorageKey = storageKey;
        ContentType = contentType;
        Width = width;
        Height = height;
        SizeBytes = sizeBytes;
        SortOrder = sortOrder;
    }

    public Guid EventId { get; private set; }

    public EventMediaKind Kind { get; private set; }

    /// <summary>Random, application-generated storage key; never derived from the uploaded file name.</summary>
    public string StorageKey { get; private set; } = string.Empty;

    public string ContentType { get; private set; } = string.Empty;

    public int Width { get; private set; }

    public int Height { get; private set; }

    public long SizeBytes { get; private set; }

    public int SortOrder { get; private set; }
}
