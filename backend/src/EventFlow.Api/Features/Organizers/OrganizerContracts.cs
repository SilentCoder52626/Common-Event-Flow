using EventFlow.Application.Organizers;
using EventFlow.Domain.Organizers;

namespace EventFlow.Api.Features.Organizers;

/// <summary>Create/update body. Validation lives in the domain (OrganizerProfileRules).</summary>
public sealed class OrganizerProfileRequest
{
    public string? DisplayName { get; set; }
    public string? Description { get; set; }
    public string? LogoUrl { get; set; }
    public string? PublicEmail { get; set; }
    public string? PublicPhone { get; set; }
    public string? WebsiteUrl { get; set; }
    public List<SocialLinkRequest>? SocialLinks { get; set; }

    public OrganizerProfileDetails ToDetails() => new(
        DisplayName,
        Description,
        LogoUrl,
        PublicEmail,
        PublicPhone,
        WebsiteUrl,
        SocialLinks?.Select(l => new SocialLinkDetails(l.Platform, l.Url)).ToList());
}

public sealed class SocialLinkRequest
{
    public SocialPlatform Platform { get; set; }
    public string? Url { get; set; }
}

public sealed record SocialLinkResponse(SocialPlatform Platform, string Url);

/// <summary>
/// Public organizer profile. Must never gain account or audit fields: a unit test pins this exact
/// list of properties.
/// </summary>
public sealed record PublicOrganizerResponse(
    Guid Id,
    string DisplayName,
    string? Description,
    string? LogoUrl,
    string? PublicEmail,
    string? PublicPhone,
    string? WebsiteUrl,
    IReadOnlyList<SocialLinkResponse> SocialLinks,
    DateTimeOffset MemberSince)
{
    public static PublicOrganizerResponse From(PublicOrganizerProfile p) => new(
        p.Id, p.DisplayName, p.Description, p.LogoUrl, p.PublicEmail, p.PublicPhone, p.WebsiteUrl,
        p.SocialLinks.Select(l => new SocialLinkResponse(l.Platform, l.Url)).ToList(), p.MemberSince);
}

/// <summary>The owner's view of their profile.</summary>
public sealed record OwnOrganizerResponse(
    Guid Id,
    string DisplayName,
    string? Description,
    string? LogoUrl,
    string? PublicEmail,
    string? PublicPhone,
    string? WebsiteUrl,
    IReadOnlyList<SocialLinkResponse> SocialLinks,
    DateTimeOffset MemberSince,
    DateTimeOffset? UpdatedAtUtc)
{
    public static OwnOrganizerResponse From(OwnOrganizerProfile own)
    {
        var p = PublicOrganizerResponse.From(own.Profile);
        return new(p.Id, p.DisplayName, p.Description, p.LogoUrl, p.PublicEmail, p.PublicPhone, p.WebsiteUrl,
            p.SocialLinks, p.MemberSince, own.UpdatedAtUtc);
    }
}
