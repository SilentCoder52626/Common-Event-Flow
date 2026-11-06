using EventFlow.Domain.Organizers;

namespace EventFlow.Application.Organizers;

/// <summary>Organizer profiles (FR-ORG-01..03). Failures throw DomainException.</summary>
public interface IOrganizerProfileService
{
    /// <summary>The caller's own profile, including owner-only fields.</summary>
    Task<OwnOrganizerProfile> GetMineAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Creates the caller's profile. Each user has at most one.</summary>
    Task<OwnOrganizerProfile> CreateAsync(Guid userId, OrganizerProfileDetails details, CancellationToken cancellationToken);

    Task<OwnOrganizerProfile> UpdateAsync(Guid userId, OrganizerProfileDetails details, CancellationToken cancellationToken);

    /// <summary>
    /// What anyone may see. Profiles of suspended or deactivated accounts are reported as not
    /// found, exactly like profiles that do not exist.
    /// </summary>
    Task<PublicOrganizerProfile> GetPublicAsync(Guid organizerId, CancellationToken cancellationToken);
}

/// <summary>
/// The public view: only fields the organizer chose to publish. Deliberately excludes the owning
/// user id, the account email and audit fields (FR-ORG-03, PRD §4.6).
/// </summary>
public sealed record PublicOrganizerProfile(
    Guid Id,
    string DisplayName,
    string? Description,
    string? LogoUrl,
    string? PublicEmail,
    string? PublicPhone,
    string? WebsiteUrl,
    IReadOnlyList<SocialLinkView> SocialLinks,
    DateTimeOffset MemberSince);

/// <summary>The owner's view: the public fields plus when the profile was last changed.</summary>
public sealed record OwnOrganizerProfile(PublicOrganizerProfile Profile, DateTimeOffset? UpdatedAtUtc);

public sealed record SocialLinkView(SocialPlatform Platform, string Url);
