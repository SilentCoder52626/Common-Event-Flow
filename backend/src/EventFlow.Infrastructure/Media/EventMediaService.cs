using EventFlow.Application.Catalog;
using EventFlow.Application.Media;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Media;

public sealed class EventMediaService : IEventMediaService
{
    private readonly AppDbContext _db;
    private readonly IEventAccessGuard _access;
    private readonly IFileStorage _storage;
    private readonly ILogger<EventMediaService> _logger;

    public EventMediaService(AppDbContext db, IEventAccessGuard access, IFileStorage storage, ILogger<EventMediaService> logger)
    {
        _db = db;
        _access = access;
        _storage = storage;
        _logger = logger;
    }

    public async Task<MediaView> SetCoverAsync(Guid organizerUserId, Guid eventId, Stream? content, CancellationToken cancellationToken)
    {
        await EnsureEditableAsync(organizerUserId, eventId, cancellationToken);
        var (bytes, info) = await ReadImageAsync(content, cancellationToken);

        var previous = await _db.EventMedia
            .Where(m => m.EventId == eventId && m.Kind == EventMediaKind.Cover)
            .ToListAsync(cancellationToken);
        _db.EventMedia.RemoveRange(previous);

        var media = await StoreAsync(eventId, EventMediaKind.Cover, bytes, info, sortOrder: 0, cancellationToken);
        await DeleteFilesAsync(previous, cancellationToken);
        _logger.LogInformation("Cover image of event {EventId} set ({Width}x{Height})", eventId, info.Width, info.Height);
        return ToView(media);
    }

    public async Task RemoveCoverAsync(Guid organizerUserId, Guid eventId, CancellationToken cancellationToken)
    {
        await EnsureEditableAsync(organizerUserId, eventId, cancellationToken);
        var covers = await _db.EventMedia
            .Where(m => m.EventId == eventId && m.Kind == EventMediaKind.Cover)
            .ToListAsync(cancellationToken);
        _db.EventMedia.RemoveRange(covers);
        await _db.SaveChangesAsync(cancellationToken);
        await DeleteFilesAsync(covers, cancellationToken);
    }

    public async Task<MediaView> AddGalleryImageAsync(Guid organizerUserId, Guid eventId, Stream? content, CancellationToken cancellationToken)
    {
        await EnsureEditableAsync(organizerUserId, eventId, cancellationToken);

        var existing = await _db.EventMedia
            .Where(m => m.EventId == eventId && m.Kind == EventMediaKind.Gallery)
            .Select(m => m.SortOrder)
            .ToListAsync(cancellationToken);
        if (existing.Count >= ImageRules.MaxGalleryImages)
        {
            throw new DomainException(
                ErrorCodes.GalleryFull, $"An event can have at most {ImageRules.MaxGalleryImages} gallery images. Remove one first.",
                ErrorType.BusinessRule);
        }

        var (bytes, info) = await ReadImageAsync(content, cancellationToken);
        var media = await StoreAsync(eventId, EventMediaKind.Gallery, bytes, info,
            sortOrder: existing.Count == 0 ? 0 : existing.Max() + 1, cancellationToken);
        return ToView(media);
    }

    public async Task RemoveGalleryImageAsync(Guid organizerUserId, Guid eventId, Guid mediaId, CancellationToken cancellationToken)
    {
        await EnsureEditableAsync(organizerUserId, eventId, cancellationToken);
        // Scoped to this event, so another event's image id behaves like a missing one.
        var media = await _db.EventMedia
            .SingleOrDefaultAsync(m => m.Id == mediaId && m.EventId == eventId && m.Kind == EventMediaKind.Gallery, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "Image not found.", ErrorType.NotFound);

        _db.EventMedia.Remove(media);
        await _db.SaveChangesAsync(cancellationToken);
        await DeleteFilesAsync([media], cancellationToken);
    }

    private async Task EnsureEditableAsync(Guid userId, Guid eventId, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(userId, eventId, EventOperation.EditDetails, cancellationToken);

        var status = await _db.Events.Where(e => e.Id == eventId).Select(e => e.Status).SingleAsync(cancellationToken);
        if (EventStatusRules.IsFinal(status))
        {
            throw new DomainException(
                ErrorCodes.EventNotEditable, $"A {status.ToString().ToLowerInvariant()} event cannot be changed.", ErrorType.BusinessRule);
        }
    }

    /// <summary>Reads at most the size limit plus one byte, then checks the content itself.</summary>
    private static async Task<(byte[] Bytes, ImageInfo Info)> ReadImageAsync(Stream? content, CancellationToken cancellationToken)
    {
        if (content is null)
        {
            throw InvalidImage("Choose an image file to upload.");
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, cancellationToken)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > ImageRules.MaxBytes)
            {
                throw InvalidImage($"The image must be at most {ImageRules.MaxBytes / (1024 * 1024)} MB.");
            }
        }

        var bytes = buffer.ToArray();
        var info = ImageInspector.Inspect(bytes)
            ?? throw InvalidImage("Upload a JPEG, PNG or WebP image.");

        if (info.Width < ImageRules.MinWidth || info.Height < ImageRules.MinHeight)
        {
            throw InvalidImage($"The image must be at least {ImageRules.MinWidth}×{ImageRules.MinHeight} pixels.");
        }
        if (info.Width > ImageRules.MaxSide || info.Height > ImageRules.MaxSide || (long)info.Width * info.Height > ImageRules.MaxPixels)
        {
            throw InvalidImage($"The image is too large: at most {ImageRules.MaxSide} pixels per side.");
        }
        return (bytes, info);
    }

    /// <summary>Writes the file, then the database row; removes the file again if the row cannot be saved.</summary>
    private async Task<EventMedia> StoreAsync(
        Guid eventId, EventMediaKind kind, byte[] bytes, ImageInfo info, int sortOrder, CancellationToken cancellationToken)
    {
        var key = $"events/{eventId:N}/{Guid.NewGuid():N}.{info.Extension}";
        using (var stream = new MemoryStream(bytes, writable: false))
        {
            await _storage.SaveAsync(key, stream, cancellationToken);
        }

        var media = new EventMedia(eventId, kind, key, info.ContentType, info.Width, info.Height, bytes.LongLength, sortOrder);
        _db.EventMedia.Add(media);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await _storage.DeleteAsync(key, CancellationToken.None);
            throw;
        }
        return media;
    }

    private async Task DeleteFilesAsync(IEnumerable<EventMedia> media, CancellationToken cancellationToken)
    {
        foreach (var m in media)
        {
            try
            {
                await _storage.DeleteAsync(m.StorageKey, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The row is gone, so the file is unreachable; a cleanup job can remove leftovers (PRD §11.3).
                _logger.LogWarning(ex, "Could not delete stored file {StorageKey}", m.StorageKey);
            }
        }
    }

    private static MediaView ToView(EventMedia m) => new(m.Id, MediaUrls.For(m.StorageKey), m.Width, m.Height, m.ContentType);

    private static DomainException InvalidImage(string message) => new(
        ErrorCodes.InvalidImage, message, ErrorType.Validation, new Dictionary<string, string[]> { ["file"] = [message] });
}
