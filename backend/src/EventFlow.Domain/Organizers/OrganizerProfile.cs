using EventFlow.Domain.Common;

namespace EventFlow.Domain.Organizers;

/// <summary>
/// A user's public organizer identity (FR-ORG-01..03). Every field here may be shown to anyone,
/// so it holds only details the user chose to publish; account details (login email, phone,
/// status) stay on the account and are never copied here.
/// </summary>
public sealed class OrganizerProfile : AuditableEntity
{
    private OrganizerProfile()
    {
        // for EF Core
    }

    public Guid UserId { get; private set; }

    public string DisplayName { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public string? LogoUrl { get; private set; }

    public string? PublicEmail { get; private set; }

    public string? PublicPhone { get; private set; }

    public string? WebsiteUrl { get; private set; }

    public List<SocialLink> SocialLinks { get; private set; } = [];

    /// <summary>Creates a profile from validated, normalized details. Throws DomainException on invalid input.</summary>
    public static OrganizerProfile Create(Guid userId, OrganizerProfileDetails details)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("A profile must belong to a user.", nameof(userId));
        }

        var profile = new OrganizerProfile { UserId = userId };
        profile.Update(details);
        return profile;
    }

    public void Update(OrganizerProfileDetails details)
    {
        var valid = OrganizerProfileRules.Normalize(details);
        DisplayName = valid.DisplayName;
        Description = valid.Description;
        LogoUrl = valid.LogoUrl;
        PublicEmail = valid.PublicEmail;
        PublicPhone = valid.PublicPhone;
        WebsiteUrl = valid.WebsiteUrl;
        SocialLinks = [.. valid.SocialLinks];
    }
}

/// <summary>A link to the organizer's page on another platform.</summary>
public sealed class SocialLink
{
    public SocialLink(SocialPlatform platform, string url)
    {
        Platform = platform;
        Url = url;
    }

    public SocialPlatform Platform { get; private set; }

    public string Url { get; private set; }
}

public enum SocialPlatform
{
    Facebook,
    Instagram,
    LinkedIn,
    X,
    YouTube,
    TikTok,
    Other,
}

/// <summary>Profile fields as supplied by the user (before normalization).</summary>
public sealed record OrganizerProfileDetails(
    string? DisplayName,
    string? Description,
    string? LogoUrl,
    string? PublicEmail,
    string? PublicPhone,
    string? WebsiteUrl,
    IReadOnlyList<SocialLinkDetails>? SocialLinks);

public sealed record SocialLinkDetails(SocialPlatform Platform, string? Url);
