using Microsoft.Extensions.Options;
using MimeKit;

namespace EventFlow.Infrastructure.Email;

public enum SmtpSecurity
{
    /// <summary>Plain connection. Local development only (Mailpit).</summary>
    None,
    StartTls,
    SslOnConnect,
}

/// <summary>Outgoing mail server, bound from the <c>Smtp</c> configuration section.</summary>
public sealed class SmtpOptions
{
    public const string SectionName = "Smtp";

    public string Host { get; set; } = string.Empty;

    public int Port { get; set; } = 587;

    public SmtpSecurity Security { get; set; } = SmtpSecurity.StartTls;

    public string? Username { get; set; }

    public string? Password { get; set; }

    public string FromAddress { get; set; } = string.Empty;

    public string FromName { get; set; } = "CommonEventFlow";

    public int TimeoutSeconds { get; set; } = 15;

    /// <summary>
    /// Also check whether the server certificate was revoked. The certificate chain and host name
    /// are always validated regardless. Turn this off only where revocation servers cannot be
    /// reached (a common cause of TLS handshake failures on macOS development machines).
    /// </summary>
    public bool CheckCertificateRevocation { get; set; } = true;
}

public sealed class SmtpOptionsValidator : IValidateOptions<SmtpOptions>
{
    public ValidateOptionsResult Validate(string? name, SmtpOptions options)
    {
        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.Host))
        {
            failures.Add("Smtp:Host is required.");
        }

        if (options.Port is < 1 or > 65535)
        {
            failures.Add("Smtp:Port must be between 1 and 65535.");
        }

        if (!IsEmailAddress(options.FromAddress))
        {
            failures.Add("Smtp:FromAddress must be a valid email address.");
        }

        if (!string.IsNullOrEmpty(options.Username) && string.IsNullOrEmpty(options.Password))
        {
            failures.Add("Smtp:Password is required when Smtp:Username is set.");
        }

        if (options.TimeoutSeconds is < 1 or > 120)
        {
            failures.Add("Smtp:TimeoutSeconds must be between 1 and 120.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    /// <summary>
    /// MimeKit alone accepts a bare name such as "no-reply" (a local mailbox), which mail
    /// providers reject at send time. Require a full user@domain address.
    /// </summary>
    private static bool IsEmailAddress(string? value) =>
        MailboxAddress.TryParse(value, out var mailbox)
        && mailbox.Address.IndexOf('@') is > 0 and var at
        && at < mailbox.Address.Length - 1
        && mailbox.Address == value?.Trim();
}
