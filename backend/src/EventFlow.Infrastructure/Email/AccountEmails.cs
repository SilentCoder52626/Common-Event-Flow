using EventFlow.Application.Common.Email;
using EventFlow.Infrastructure.Notifications;

namespace EventFlow.Infrastructure.Email;

/// <summary>Account email content, laid out by <see cref="EmailLayout"/> (which encodes every value).</summary>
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
        string toAddress, string name, string subject, string intro, string actionLabel, string link, string outro) =>
        EmailLayout.Render(toAddress, name, new EmailContent(subject, [intro], new EmailAction(actionLabel, link), Footnote: outro));

    private static string Describe(TimeSpan span) =>
        span.TotalHours >= 1 && span.TotalHours % 1 == 0
            ? span.TotalHours == 1 ? "1 hour" : $"{span.TotalHours:0} hours"
            : $"{span.TotalMinutes:0} minutes";
}
