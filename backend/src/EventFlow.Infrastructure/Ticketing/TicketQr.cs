using QRCoder;

namespace EventFlow.Infrastructure.Ticketing;

/// <summary>
/// What a ticket's QR code carries: "EFT1." and the ticket's secret token, nothing else (PRD §12.6:
/// no personal data, no sequential ids). The prefix says what the code is and which format, so the
/// check-in scanner can tell a ticket from any other QR code and the format can change later.
/// </summary>
public static class TicketQr
{
    public const string Prefix = "EFT1.";

    /// <summary>Base64url of 32 bytes.</summary>
    public const int TokenLength = 43;

    public static string Payload(string token)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);
        return Prefix + token;
    }

    /// <summary>The token from a scanned code; false for anything that is not one of our tickets.</summary>
    public static bool TryReadToken(string? scanned, out string token)
    {
        token = string.Empty;
        var text = scanned?.Trim();
        if (text is null || text.Length != Prefix.Length + TokenLength || !text.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }
        var candidate = text[Prefix.Length..];
        if (!candidate.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
        {
            return false;
        }
        token = candidate;
        return true;
    }

    /// <summary>
    /// A PNG of the code: error correction level Q (still scans with a quarter of it smudged or under
    /// a phone's screen glare), black on white with the standard quiet zone.
    /// </summary>
    public static byte[] Png(string payload, int pixelsPerModule = 10)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.Q);
        return new PngByteQRCode(data).GetGraphic(pixelsPerModule);
    }
}
