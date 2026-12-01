using System.Buffers.Binary;
using System.IO.Compression;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;

namespace EventFlow.UnitTests.TestDoubles;

/// <summary>
/// Reads a QR code back out of a PNG, as a phone camera would read the screen: a minimal PNG
/// decoder (greyscale or palette, 1 or 8 bits, unfiltered or "Sub"/"Up" rows) feeding ZXing.
/// </summary>
public static class QrReader
{
    public static (string Text, int Width, int Height) Read(byte[] png)
    {
        var (width, height, luminance) = Decode(png);
        var source = new RGBLuminanceSource(luminance, width, height, RGBLuminanceSource.BitmapFormat.Gray8);
        var result = new QRCodeReader().decode(new BinaryBitmap(new HybridBinarizer(source)))
            ?? throw new InvalidOperationException("No QR code found in the image.");
        return (result.Text, width, height);
    }

    private static (int Width, int Height, byte[] Luminance) Decode(byte[] png)
    {
        if (!png.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            throw new InvalidOperationException("Not a PNG.");
        }
        int width = 0, height = 0, depth = 0, colour = 0, pos = 8;
        byte[]? palette = null;
        using var idat = new MemoryStream();
        while (pos < png.Length)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(pos));
            var type = System.Text.Encoding.ASCII.GetString(png, pos + 4, 4);
            var data = png.AsSpan(pos + 8, length);
            switch (type)
            {
                case "IHDR":
                    width = BinaryPrimitives.ReadInt32BigEndian(data);
                    height = BinaryPrimitives.ReadInt32BigEndian(data[4..]);
                    depth = data[8];
                    colour = data[9];
                    if (data[12] != 0)
                    {
                        throw new NotSupportedException("Interlaced PNG.");
                    }
                    break;
                case "PLTE":
                    palette = data.ToArray();
                    break;
                case "IDAT":
                    idat.Write(data);
                    break;
            }
            pos += 12 + length;
        }
        if (colour is not (0 or 3) || depth is not (1 or 8))
        {
            throw new NotSupportedException($"PNG colour type {colour}, depth {depth}.");
        }

        idat.Position = 0;
        using var z = new ZLibStream(idat, CompressionMode.Decompress);
        using var raw = new MemoryStream();
        z.CopyTo(raw);
        var bytes = raw.ToArray();
        var stride = (width * depth + 7) / 8;
        var previous = new byte[stride];
        var luminance = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            var filter = bytes[y * (stride + 1)];
            var row = bytes.AsSpan(y * (stride + 1) + 1, stride).ToArray();
            for (var i = 0; i < stride; i++)
            {
                row[i] = filter switch
                {
                    0 => row[i],
                    1 => (byte)(row[i] + (i > 0 ? row[i - 1] : 0)),
                    2 => (byte)(row[i] + previous[i]),
                    _ => throw new NotSupportedException($"PNG row filter {filter}."),
                };
            }
            for (var x = 0; x < width; x++)
            {
                var value = depth == 8 ? row[x] : (row[x / 8] >> (7 - (x % 8))) & 1;
                luminance[y * width + x] = colour == 3 && palette is not null
                    ? palette[value * 3] // palette entries are greys here
                    : depth == 1 ? (byte)(value * 255) : (byte)value;
            }
            previous = row;
        }
        return (width, height, luminance);
    }
}
