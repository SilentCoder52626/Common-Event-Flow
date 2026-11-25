namespace EventFlow.Application.Media;

/// <summary>Accepted image formats, detected from file content (never from name or MIME header).</summary>
public enum ImageFormat
{
    Jpeg,
    Png,
    WebP,
}

public sealed record ImageInfo(ImageFormat Format, int Width, int Height)
{
    public string ContentType => Format switch
    {
        ImageFormat.Jpeg => "image/jpeg",
        ImageFormat.Png => "image/png",
        _ => "image/webp",
    };

    public string Extension => Format switch
    {
        ImageFormat.Jpeg => "jpg",
        ImageFormat.Png => "png",
        _ => "webp",
    };
}

/// <summary>Upload limits for event images (PRD §10.3: validate type, size and content).</summary>
public static class ImageRules
{
    public const long MaxBytes = 5 * 1024 * 1024;
    public const int MinWidth = 320;
    public const int MinHeight = 180;
    public const int MaxSide = 8000;

    /// <summary>Caps decoded size: a small file declaring huge dimensions (a "decompression bomb") is refused.</summary>
    public const long MaxPixels = 40_000_000;

    public const int MaxGalleryImages = 10;

    /// <summary>Request-size limit for upload endpoints: the file plus multipart overhead.</summary>
    public const long MaxRequestBytes = MaxBytes + (256 * 1024);
}
