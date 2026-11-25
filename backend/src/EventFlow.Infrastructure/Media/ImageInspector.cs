using System.Buffers.Binary;
using EventFlow.Application.Media;

namespace EventFlow.Infrastructure.Media;

/// <summary>
/// Identifies JPEG, PNG and WebP files from their bytes and reads their dimensions from the header
/// without decoding pixels. Anything else (SVG, GIF, HTML or text renamed to .png…) is refused.
/// </summary>
public static class ImageInspector
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Returns null when the bytes are not a supported, well-formed image header.</summary>
    public static ImageInfo? Inspect(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith(PngSignature))
        {
            return Png(data);
        }
        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
        {
            return Jpeg(data);
        }
        if (data.Length >= 12 && data[..4].SequenceEqual("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8))
        {
            return WebP(data);
        }
        return null;
    }

    private static ImageInfo? Png(ReadOnlySpan<byte> d)
    {
        // Signature, then the IHDR chunk must come first: length(4)=13, "IHDR", width(4), height(4) big-endian.
        if (d.Length < 24 || !d[12..16].SequenceEqual("IHDR"u8))
        {
            return null;
        }
        return Make(ImageFormat.Png, BinaryPrimitives.ReadInt32BigEndian(d[16..20]), BinaryPrimitives.ReadInt32BigEndian(d[20..24]));
    }

    private static ImageInfo? Jpeg(ReadOnlySpan<byte> d)
    {
        // Walk the marker segments until a Start-Of-Frame (C0-CF except C4 DHT, C8 JPG, CC DAC).
        var i = 2;
        while (i + 9 < d.Length)
        {
            if (d[i] != 0xFF)
            {
                return null;
            }
            var marker = d[i + 1];
            if (marker == 0xFF)
            {
                i++; // fill byte
                continue;
            }
            if (marker is 0xD8 or 0x01 or (>= 0xD0 and <= 0xD7))
            {
                i += 2; // markers without a length
                continue;
            }
            var length = BinaryPrimitives.ReadUInt16BigEndian(d[(i + 2)..(i + 4)]);
            if (length < 2)
            {
                return null;
            }
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
            {
                var height = BinaryPrimitives.ReadUInt16BigEndian(d[(i + 5)..(i + 7)]);
                var width = BinaryPrimitives.ReadUInt16BigEndian(d[(i + 7)..(i + 9)]);
                return Make(ImageFormat.Jpeg, width, height);
            }
            if (marker == 0xDA)
            {
                return null; // image data started before any frame header: malformed
            }
            i += 2 + length;
        }
        return null;
    }

    private static ImageInfo? WebP(ReadOnlySpan<byte> d)
    {
        if (d.Length < 30)
        {
            return null;
        }
        var chunk = d[12..16];
        if (chunk.SequenceEqual("VP8X"u8))
        {
            // Extended: canvas width-1 and height-1 as 24-bit little-endian at offsets 24 and 27.
            var w = 1 + (d[24] | (d[25] << 8) | (d[26] << 16));
            var h = 1 + (d[27] | (d[28] << 8) | (d[29] << 16));
            return Make(ImageFormat.WebP, w, h);
        }
        if (chunk.SequenceEqual("VP8 "u8))
        {
            // Lossy: frame tag (3 bytes), start code 9D 01 2A, then 14-bit width and height.
            if (d[23] != 0x9D || d[24] != 0x01 || d[25] != 0x2A)
            {
                return null;
            }
            return Make(ImageFormat.WebP, BinaryPrimitives.ReadUInt16LittleEndian(d[26..28]) & 0x3FFF,
                BinaryPrimitives.ReadUInt16LittleEndian(d[28..30]) & 0x3FFF);
        }
        if (chunk.SequenceEqual("VP8L"u8))
        {
            // Lossless: signature 0x2F, then 14-bit width-1 and height-1 packed little-endian.
            if (d[20] != 0x2F)
            {
                return null;
            }
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(d[21..25]);
            return Make(ImageFormat.WebP, (int)(bits & 0x3FFF) + 1, (int)((bits >> 14) & 0x3FFF) + 1);
        }
        return null;
    }

    private static ImageInfo? Make(ImageFormat format, int width, int height) =>
        width > 0 && height > 0 ? new ImageInfo(format, width, height) : null;
}
