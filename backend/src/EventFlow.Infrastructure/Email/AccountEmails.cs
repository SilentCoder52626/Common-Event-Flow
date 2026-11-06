using System.Net;
using EventFlow.Application.Common.Email;

namespace EventFlow.Infrastructure.Email;

/// <summary>
/// Account email content. User-supplied values (the name) are HTML-encoded, so a name such as
/// "&lt;a href=…&gt;" cannot inject markup or links into the email.
/// </summary>
public static class AccountEmails
{
    public static EmailMessage VerifyEmail(string toAddress, string name, string link, TimeSpan validFor) => Build(
        toAddress,
        name,
        subject: "Confirm your email address",
        intro: "Thanks for joining CommonEventFlow. Confirm your email address to start booking and organizing events.",
        actionLabel: "Confirm email",
        link: link,
        outro: $"This link expires in {Describe(validFor)}. If you did not create an account, you can ignore this email.");

    public static EmailMessage ResetPassword(string toAddress, string name, string link, TimeSpan validFor) => Build(
        toAddress,
        name,
        subject: "Reset your password",
        intro: "We received a request to reset the password for your CommonEventFlow account.",
        actionLabel: "Choose a new password",
        link: link,
        outro: $"This link expires in {Describe(validFor)} and can be used once. If you did not ask for this, ignore this email; your password stays the same.");

    public static EmailMessage PasswordChanged(string toAddress, string name, string forgotPasswordLink) => Build(
        toAddress,
        name,
        subject: "Your password was changed",
        intro: "The password for your CommonEventFlow account was just changed, and all devices were signed out.",
        actionLabel: "This wasn't me: reset my password",
        link: forgotPasswordLink,
        outro: "If you made this change, no action is needed.");

    private static EmailMessage Build(
        string toAddress, string name, string subject, string intro, string actionLabel, string link, string outro)
    {
        var greeting = string.IsNullOrWhiteSpace(name) ? "Hello," : $"Hello {name},";

        var text = $"{greeting}\n\n{intro}\n\n{actionLabel}: {link}\n\n{outro}\n\n— CommonEventFlow\n";

        var html = $"""
            <!doctype html>
            <html lang="en">
            <body style="margin:0;padding:24px;background:#f6f7f9;font-family:Arial,Helvetica,sans-serif;color:#1d2433">
              <table role="presentation" width="100%" style="max-width:560px;margin:0 auto;background:#ffffff;border-radius:10px;padding:32px">
                <tr><td>
                  <p style="font-size:16px;margin:0 0 16px">{Encode(greeting)}</p>
                  <p style="font-size:16px;line-height:1.5;margin:0 0 24px">{Encode(intro)}</p>
                  <p style="margin:0 0 24px">
                    <a href="{Encode(link)}" style="display:inline-block;background:#1f5fbf;color:#ffffff;text-decoration:none;padding:12px 20px;border-radius:8px;font-weight:bold">{Encode(actionLabel)}</a>
                  </p>
                  <p style="font-size:13px;line-height:1.5;color:#5b6475;margin:0 0 8px">If the button does not work, copy this link into your browser:<br><span style="word-break:break-all">{Encode(link)}</span></p>
                  <p style="font-size:13px;line-height:1.5;color:#5b6475;margin:16px 0 0">{Encode(outro)}</p>
                </td></tr>
              </table>
            </body>
            </html>
            """;

        return new EmailMessage(toAddress, name, subject, text, html);
    }

    private static string Encode(string value) => WebUtility.HtmlEncode(value);

    private static string Describe(TimeSpan span) =>
        span.TotalHours >= 1 && span.TotalHours % 1 == 0
            ? span.TotalHours == 1 ? "1 hour" : $"{span.TotalHours:0} hours"
            : $"{span.TotalMinutes:0} minutes";
}
