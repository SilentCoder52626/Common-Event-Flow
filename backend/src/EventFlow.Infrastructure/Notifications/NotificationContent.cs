using System.Text.Json;
using EventFlow.Application.Common.Email;
using Microsoft.AspNetCore.DataProtection;

namespace EventFlow.Infrastructure.Notifications;

/// <summary>
/// Encrypts a queued email's bodies with ASP.NET Core Data Protection (the keys the app already
/// keeps), because they can carry secrets such as a password-reset link. Only the sender reads them.
/// </summary>
public sealed class NotificationContent
{
    public const string Purpose = "EventFlow.Notifications.Content.v1";

    private readonly IDataProtector _protector;

    public NotificationContent(IDataProtectionProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        _protector = provider.CreateProtector(Purpose);
    }

    private sealed record Body(string Text, string Html, IReadOnlyList<EmailInlineImage>? Images);

    public string Protect(EmailMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return _protector.Protect(JsonSerializer.Serialize(new Body(message.TextBody, message.HtmlBody, message.InlineImages)));
    }

    /// <summary>The bodies again; throws CryptographicException if the keys can no longer read them.</summary>
    public (string Text, string Html, IReadOnlyList<EmailInlineImage>? Images) Unprotect(string protectedContent)
    {
        var body = JsonSerializer.Deserialize<Body>(_protector.Unprotect(protectedContent))
            ?? throw new InvalidOperationException("Empty notification content.");
        return (body.Text, body.Html, body.Images);
    }
}
