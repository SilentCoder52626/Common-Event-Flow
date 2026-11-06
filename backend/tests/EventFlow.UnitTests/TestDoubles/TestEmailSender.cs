using System.Text.RegularExpressions;
using EventFlow.Application.Common.Email;

namespace EventFlow.UnitTests.TestDoubles;

/// <summary>Captures sent emails; can simulate a failing mail server.</summary>
public sealed partial class TestEmailSender : IEmailSender
{
    private readonly List<EmailMessage> _sent = [];

    public IReadOnlyList<EmailMessage> Sent => _sent;

    public bool Fail { get; set; }

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        if (Fail)
        {
            throw new InvalidOperationException("SMTP server unavailable (simulated).");
        }
        _sent.Add(message);
        return Task.CompletedTask;
    }

    public EmailMessage LastTo(string address) =>
        _sent.Last(m => string.Equals(m.ToAddress, address, StringComparison.OrdinalIgnoreCase));

    public void Clear() => _sent.Clear();

    /// <summary>Extracts userId and token from the account link in an email, as the web app would.</summary>
    public static (Guid UserId, string Token) ParseLink(EmailMessage message)
    {
        var match = LinkPattern().Match(message.TextBody);
        if (!match.Success)
        {
            throw new InvalidOperationException("No account link found in the email.");
        }
        return (Guid.Parse(match.Groups["user"].Value), match.Groups["token"].Value);
    }

    [GeneratedRegex(@"userId=(?<user>[0-9a-f-]{36})&token=(?<token>[A-Za-z0-9_-]+)")]
    private static partial Regex LinkPattern();
}
