namespace EventFlow.Application.Common.Email;

/// <summary>
/// Sends one email. Implementations may throw on delivery failure; callers decide whether a
/// failure should fail the operation. (Queued delivery with retries arrives in Phase 8.1.)
/// </summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

/// <summary>An email with plain-text and HTML bodies (text is the fallback for simple clients).</summary>
public sealed record EmailMessage(string ToAddress, string? ToName, string Subject, string TextBody, string HtmlBody);
