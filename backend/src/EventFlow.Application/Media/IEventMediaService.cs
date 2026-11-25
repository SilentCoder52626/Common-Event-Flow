namespace EventFlow.Application.Media;

/// <summary>
/// Event images (FR-EVT-07). Every method checks event access first (403/404) and refuses
/// cancelled or completed events. Invalid files: 400 INVALID_IMAGE on field "file".
/// </summary>
public interface IEventMediaService
{
    /// <summary>Sets or replaces the cover image; the previous file is deleted.</summary>
    Task<MediaView> SetCoverAsync(Guid organizerUserId, Guid eventId, Stream? content, CancellationToken cancellationToken);

    Task RemoveCoverAsync(Guid organizerUserId, Guid eventId, CancellationToken cancellationToken);

    /// <summary>Adds a gallery image (at most <see cref="ImageRules.MaxGalleryImages"/>; 422 GALLERY_FULL beyond).</summary>
    Task<MediaView> AddGalleryImageAsync(Guid organizerUserId, Guid eventId, Stream? content, CancellationToken cancellationToken);

    Task RemoveGalleryImageAsync(Guid organizerUserId, Guid eventId, Guid mediaId, CancellationToken cancellationToken);
}

public sealed record MediaView(Guid Id, string Url, int Width, int Height, string ContentType);

public static class MediaUrls
{
    public const string Prefix = "/api/v1/media/";

    /// <summary>Same-origin URL the web app can use directly in an &lt;img&gt;.</summary>
    public static string For(string storageKey) => Prefix + storageKey;
}
