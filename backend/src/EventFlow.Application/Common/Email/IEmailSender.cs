namespace EventFlow.Application.Common.Email;

/// <summary>
/// Sends one email. Implementations may throw on delivery failure; callers decide whether a
/// failure should fail the operation. Platform code queues emails through the notification outbox instead.
/// </summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

/// <summary>
/// An email with plain-text and HTML bodies (text is the fallback for simple clients). InlineImages are
/// shown in the HTML body where it says "cid:{ContentId}" (a ticket's QR code), not as attachments to open.
/// </summary>
public sealed record EmailMessage(
    string ToAddress, string? ToName, string Subject, string TextBody, string HtmlBody, IReadOnlyList<EmailInlineImage>? InlineImages = null);

/// <summary>A PNG shown inside an email's HTML body.</summary>
public sealed record EmailInlineImage(string ContentId, string FileName, byte[] Png);
