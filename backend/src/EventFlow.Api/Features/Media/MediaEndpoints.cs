using EventFlow.Api.Features.Events;
using EventFlow.Api.Infrastructure.RateLimiting;
using EventFlow.Application.Common;
using EventFlow.Application.Media;
using EventFlow.Infrastructure.Media;
using FastEndpoints;
using Microsoft.AspNetCore.Mvc;

namespace EventFlow.Api.Features.Media;

public sealed class UploadImageRequest
{
    public Guid EventId { get; set; }

    /// <summary>JPEG, PNG or WebP; at most 5 MB; at least 320×180 pixels.</summary>
    public IFormFile? File { get; set; }
}

public sealed class EventMediaRequest
{
    public Guid EventId { get; set; }
    public Guid MediaId { get; set; }
}

public sealed class EventOnlyRequest
{
    public Guid EventId { get; set; }
}

/// <summary>Common configuration for the image upload endpoints.</summary>
public abstract class ImageUploadEndpoint : Endpoint<UploadImageRequest, MediaResponse>
{
    protected void ConfigureUpload(string summary)
    {
        AllowFileUploads();
        Options(x => x
            .RequireRateLimiting(RateLimitPolicies.Uploads)
            // Reject oversized bodies before they are buffered.
            .WithMetadata(new RequestSizeLimitAttribute(ImageRules.MaxRequestBytes)));
        Description(b => b
            .WithTags("Organizer events")
            .ProducesProblemDetails(StatusCodes.Status400BadRequest)
            .ProducesProblemDetails(StatusCodes.Status403Forbidden)
            .ProducesProblemDetails(StatusCodes.Status404NotFound));
        Summary(s =>
        {
            s.Summary = summary;
            s.Description =
                "Multipart form with a \"file\" field: JPEG, PNG or WebP (checked from the file's content), at most 5 MB, " +
                "at least 320×180 and at most 8000 pixels per side. 400 INVALID_IMAGE otherwise.";
        });
    }
}

public sealed class SetCoverImageEndpoint : ImageUploadEndpoint
{
    private readonly IEventMediaService _media;
    private readonly ICurrentUser _currentUser;

    public SetCoverImageEndpoint(IEventMediaService media, ICurrentUser currentUser)
    {
        _media = media;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Put("/organizer/events/{eventId:guid}/cover");
        Version(1);
        ConfigureUpload("Set or replace the event's cover image.");
    }

    public override async Task HandleAsync(UploadImageRequest req, CancellationToken ct)
    {
        await using var stream = req.File?.OpenReadStream();
        var media = await _media.SetCoverAsync(_currentUser.RequireUserId(), req.EventId, stream, ct);
        await Send.OkAsync(MediaResponse.From(media), ct);
    }
}

public sealed class RemoveCoverImageEndpoint : Endpoint<EventOnlyRequest>
{
    private readonly IEventMediaService _media;
    private readonly ICurrentUser _currentUser;

    public RemoveCoverImageEndpoint(IEventMediaService media, ICurrentUser currentUser)
    {
        _media = media;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Delete("/organizer/events/{eventId:guid}/cover");
        Version(1);
        Description(b => b.WithTags("Organizer events").Produces(StatusCodes.Status204NoContent));
        Summary(s => s.Summary = "Remove the event's cover image.");
    }

    public override async Task HandleAsync(EventOnlyRequest req, CancellationToken ct)
    {
        await _media.RemoveCoverAsync(_currentUser.RequireUserId(), req.EventId, ct);
        await Send.NoContentAsync(ct);
    }
}

public sealed class AddGalleryImageEndpoint : ImageUploadEndpoint
{
    private readonly IEventMediaService _media;
    private readonly ICurrentUser _currentUser;

    public AddGalleryImageEndpoint(IEventMediaService media, ICurrentUser currentUser)
    {
        _media = media;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Post("/organizer/events/{eventId:guid}/gallery");
        Version(1);
        ConfigureUpload($"Add a gallery image (at most {ImageRules.MaxGalleryImages}; 422 GALLERY_FULL beyond).");
    }

    public override async Task HandleAsync(UploadImageRequest req, CancellationToken ct)
    {
        await using var stream = req.File?.OpenReadStream();
        var media = await _media.AddGalleryImageAsync(_currentUser.RequireUserId(), req.EventId, stream, ct);
        await Send.ResponseAsync(MediaResponse.From(media), StatusCodes.Status201Created, ct);
    }
}

public sealed class RemoveGalleryImageEndpoint : Endpoint<EventMediaRequest>
{
    private readonly IEventMediaService _media;
    private readonly ICurrentUser _currentUser;

    public RemoveGalleryImageEndpoint(IEventMediaService media, ICurrentUser currentUser)
    {
        _media = media;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Delete("/organizer/events/{eventId:guid}/gallery/{mediaId:guid}");
        Version(1);
        Description(b => b.WithTags("Organizer events").Produces(StatusCodes.Status204NoContent));
        Summary(s => s.Summary = "Remove a gallery image.");
    }

    public override async Task HandleAsync(EventMediaRequest req, CancellationToken ct)
    {
        await _media.RemoveGalleryImageAsync(_currentUser.RequireUserId(), req.EventId, req.MediaId, ct);
        await Send.NoContentAsync(ct);
    }
}

/// <summary>
/// Serves uploaded images. Keys are random and unguessable; anything that is not a well-formed
/// key is a plain 404. Responses carry headers that stop browsers treating a file as anything but
/// an image, and long cache lifetimes (a key's content never changes).
/// </summary>
public sealed class GetMediaEndpoint : EndpointWithoutRequest
{
    private readonly IFileStorage _storage;

    public GetMediaEndpoint(IFileStorage storage) => _storage = storage;

    public override void Configure()
    {
        Get("/media/{**key}");
        Version(1);
        AllowAnonymous();
        Description(b => b.WithTags("Media").ExcludeFromDescription());
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var key = Route<string>("key", isRequired: false);
        if (!LocalFileStorage.IsValidKey(key) || await _storage.OpenReadAsync(key!, ct) is not { } stream)
        {
            await Send.NotFoundAsync(ct);
            return;
        }

        var contentType = Path.GetExtension(key) switch
        {
            ".jpg" => "image/jpeg",
            ".png" => "image/png",
            _ => "image/webp",
        };
        HttpContext.Response.Headers.XContentTypeOptions = "nosniff";
        HttpContext.Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
        HttpContext.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        await Send.StreamAsync(stream, contentType: contentType, cancellation: ct);
    }
}
