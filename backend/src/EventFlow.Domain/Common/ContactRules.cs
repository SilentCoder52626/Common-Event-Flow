using System.Net.Mail;
using System.Text.RegularExpressions;

namespace EventFlow.Domain.Common;

/// <summary>The one definition of a valid email address and phone number, wherever people give them.</summary>
public static partial class ContactRules
{
    public const int EmailMaxLength = 256;

    /// <summary>A single plain address with a dotted domain, e.g. "asha@example.com".</summary>
    public static bool IsEmail(string value) =>
        value.Length <= EmailMaxLength
        && MailAddress.TryCreate(value, out var address)
        && address.Address == value
        && address.Host.Contains('.', StringComparison.Ordinal);

    /// <summary>Digits with optional +country code, spaces, dashes and brackets, 7-20 characters.</summary>
    public static bool IsPhone(string value) => PhonePattern().IsMatch(value);

    [GeneratedRegex(@"^\+?[0-9(][0-9 ()-]{5,18}[0-9]$")]
    private static partial Regex PhonePattern();
}
