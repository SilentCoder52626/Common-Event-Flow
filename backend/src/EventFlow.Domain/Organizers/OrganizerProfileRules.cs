using System.Net.Mail;
using System.Text.RegularExpressions;
using EventFlow.Domain.Common.Errors;

namespace EventFlow.Domain.Organizers;

/// <summary>
/// The single definition of a valid organizer profile. Values are trimmed, blanks become null,
/// and every problem is reported against its request field so the UI can show it inline.
/// </summary>
/// <summary>Profile fields after validation: trimmed, blanks as null, required values present.</summary>
public sealed record NormalizedOrganizerProfile(
    string DisplayName,
    string? Description,
    string? LogoUrl,
    string? PublicEmail,
    string? PublicPhone,
    string? WebsiteUrl,
    IReadOnlyList<SocialLink> SocialLinks);

public static partial class OrganizerProfileRules
{
    public const int DisplayNameMinLength = 2;
    public const int DisplayNameMaxLength = 100;
    public const int DescriptionMaxLength = 2000;
    public const int UrlMaxLength = 500;
    public const int EmailMaxLength = 256;
    public const int MaxSocialLinks = 6;

    public static NormalizedOrganizerProfile Normalize(OrganizerProfileDetails input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = new Dictionary<string, List<string>>();
        void Fail(string field, string message)
        {
            if (!errors.TryGetValue(field, out var list))
            {
                errors[field] = list = [];
            }
            list.Add(message);
        }

        var displayName = Clean(input.DisplayName);
        if (displayName is null || displayName.Length < DisplayNameMinLength)
        {
            Fail("displayName", $"Display name must be at least {DisplayNameMinLength} characters.");
        }
        else if (displayName.Length > DisplayNameMaxLength)
        {
            Fail("displayName", $"Display name must be at most {DisplayNameMaxLength} characters.");
        }

        var description = Clean(input.Description);
        if (description?.Length > DescriptionMaxLength)
        {
            Fail("description", $"Description must be at most {DescriptionMaxLength} characters.");
        }

        var logoUrl = Clean(input.LogoUrl);
        if (logoUrl is not null && !IsWebUrl(logoUrl, requireHttps: true))
        {
            // Images load automatically on the public page, so plain http (mixed content) is refused.
            Fail("logoUrl", "Logo must be an https:// image address.");
        }

        var websiteUrl = Clean(input.WebsiteUrl);
        if (websiteUrl is not null && !IsWebUrl(websiteUrl))
        {
            Fail("websiteUrl", "Website must start with http:// or https://.");
        }

        var publicEmail = Clean(input.PublicEmail);
        if (publicEmail is not null && !IsEmail(publicEmail))
        {
            Fail("publicEmail", "Enter a valid email address.");
        }

        var publicPhone = Clean(input.PublicPhone);
        if (publicPhone is not null && !PhonePattern().IsMatch(publicPhone))
        {
            Fail("publicPhone", "Enter a phone number with digits, optionally starting with + and a country code.");
        }

        var links = new List<SocialLink>();
        var supplied = input.SocialLinks ?? [];
        if (supplied.Count > MaxSocialLinks)
        {
            Fail("socialLinks", $"Add at most {MaxSocialLinks} social links.");
        }

        for (var i = 0; i < supplied.Count && i < MaxSocialLinks; i++)
        {
            var link = supplied[i];
            var url = Clean(link.Url);
            if (!Enum.IsDefined(link.Platform))
            {
                Fail($"socialLinks[{i}].platform", "Unknown platform.");
            }
            else if (url is null || !IsWebUrl(url))
            {
                Fail($"socialLinks[{i}].url", "Link must start with http:// or https://.");
            }
            else if (link.Platform != SocialPlatform.Other && links.Any(l => l.Platform == link.Platform))
            {
                Fail($"socialLinks[{i}].platform", $"Only one {link.Platform} link is allowed.");
            }
            else
            {
                links.Add(new SocialLink(link.Platform, url));
            }
        }

        if (errors.Count > 0)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The organizer profile has invalid fields.",
                ErrorType.Validation,
                errors.ToDictionary(e => e.Key, e => e.Value.ToArray()));
        }

        return new NormalizedOrganizerProfile(displayName!, description, logoUrl, publicEmail, publicPhone, websiteUrl, links);
    }

    /// <summary>
    /// Only absolute http(s) URLs with a host. This is what keeps <c>javascript:</c> and
    /// <c>data:</c> links, which would run in a visitor's browser, off public pages.
    /// </summary>
    public static bool IsWebUrl(string value, bool requireHttps = false) =>
        value.Length <= UrlMaxLength
        && Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || (!requireHttps && uri.Scheme == Uri.UriSchemeHttp))
        && !string.IsNullOrEmpty(uri.Host)
        && string.IsNullOrEmpty(uri.UserInfo); // no "https://user:pass@host" credential links

    private static bool IsEmail(string value) =>
        value.Length <= EmailMaxLength
        && MailAddress.TryCreate(value, out var address)
        && address.Address == value
        && address.Host.Contains('.', StringComparison.Ordinal);

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    [GeneratedRegex(@"^\+?[0-9(][0-9 ()-]{5,18}[0-9]$")]
    private static partial Regex PhonePattern();
}
