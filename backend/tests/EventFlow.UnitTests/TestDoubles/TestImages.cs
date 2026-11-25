using System.Buffers.Binary;
using System.Text;

namespace EventFlow.UnitTests.TestDoubles;

/// <summary>Builds image headers byte by byte, so dimension parsing is tested against the formats' specs.</summary>
public static class TestImages
{
    public static byte[] Png(int width = 1200, int height = 630)
    {
        var bytes = new List<byte> { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13 };
        bytes.AddRange("IHDR"u8.ToArray());
        bytes.AddRange(BigEndian(width));
        bytes.AddRange(BigEndian(height));
        bytes.AddRange(new byte[] { 8, 6, 0, 0, 0, 0, 0, 0, 0 }); // bit depth, colour type, …, CRC
        bytes.AddRange(new byte[200]);
        return [.. bytes];
    }

    /// <summary>JPEG with an APP0 segment and a DHT table before the frame header, as real encoders write.</summary>
    public static byte[] Jpeg(int width = 1200, int height = 630, byte sofMarker = 0xC0)
    {
        var bytes = new List<byte> { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 };
        bytes.AddRange("JFIF\0"u8.ToArray());
        bytes.AddRange(new byte[] { 1, 1, 0, 0, 1, 0, 1, 0, 0 });
        bytes.AddRange(new byte[] { 0xFF, 0xC4, 0x00, 0x04, 0x00, 0x00 }); // DHT (skipped)
        bytes.AddRange(new byte[] { 0xFF, sofMarker, 0x00, 0x11, 0x08 });
        bytes.AddRange(BigEndian16(height));
        bytes.AddRange(BigEndian16(width));
        bytes.AddRange(new byte[] { 3, 1, 0x22, 0, 2, 0x11, 1, 3, 0x11, 1 });
        bytes.AddRange(new byte[200]);
        return [.. bytes];
    }

    public static byte[] WebPExtended(int width = 1200, int height = 630)
    {
        var bytes = Riff("VP8X");
        bytes.AddRange(new byte[] { 10, 0, 0, 0, 0, 0, 0, 0 }); // chunk size, flags, reserved
        bytes.AddRange(LittleEndian24(width - 1));
        bytes.AddRange(LittleEndian24(height - 1));
        bytes.AddRange(new byte[200]);
        return [.. bytes];
    }

    public static byte[] WebPLossless(int width = 1200, int height = 630)
    {
        var bytes = Riff("VP8L");
        bytes.AddRange(new byte[] { 0, 0, 0, 0, 0x2F });
        var bits = (uint)(width - 1) | ((uint)(height - 1) << 14);
        bytes.AddRange(BitConverter.GetBytes(bits));
        bytes.AddRange(new byte[200]);
        return [.. bytes];
    }

    public static byte[] WebPLossy(int width = 1200, int height = 630)
    {
        var bytes = Riff("VP8 ");
        bytes.AddRange(new byte[] { 0, 0, 0, 0, 0, 0, 0, 0x9D, 0x01, 0x2A });
        bytes.AddRange(BitConverter.GetBytes((ushort)width));
        bytes.AddRange(BitConverter.GetBytes((ushort)height));
        bytes.AddRange(new byte[200]);
        return [.. bytes];
    }

    public static byte[] Text(string content) => Encoding.UTF8.GetBytes(content);

    private static List<byte> Riff(string chunk)
    {
        var bytes = new List<byte>();
        bytes.AddRange("RIFF"u8.ToArray());
        bytes.AddRange(new byte[] { 0, 1, 0, 0 });
        bytes.AddRange("WEBP"u8.ToArray());
        bytes.AddRange(Encoding.ASCII.GetBytes(chunk));
        return bytes;
    }

    private static byte[] BigEndian(int v)
    {
        var b = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(b, v);
        return b;
    }

    private static byte[] BigEndian16(int v)
    {
        var b = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(b, (ushort)v);
        return b;
    }

    private static byte[] LittleEndian24(int v) => [(byte)v, (byte)(v >> 8), (byte)(v >> 16)];
}
