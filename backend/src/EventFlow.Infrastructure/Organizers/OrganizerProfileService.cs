using EventFlow.Application.Organizers;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Identity;
using EventFlow.Domain.Organizers;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Organizers;

public sealed class OrganizerProfileService : IOrganizerProfileService
{
    private readonly AppDbContext _db;
    private readonly ILogger<OrganizerProfileService> _logger;

    public OrganizerProfileService(AppDbContext db, ILogger<OrganizerProfileService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<OwnOrganizerProfile> GetMineAsync(Guid userId, CancellationToken cancellationToken)
    {
        var profile = await _db.OrganizerProfiles.AsNoTracking()
            .SingleOrDefaultAsync(p => p.UserId == userId, cancellationToken)
            ?? throw NotCreatedYet();
        return ToOwnView(profile);
    }

    public async Task<OwnOrganizerProfile> CreateAsync(
        Guid userId, OrganizerProfileDetails details, CancellationToken cancellationToken)
    {
        if (await _db.OrganizerProfiles.AnyAsync(p => p.UserId == userId, cancellationToken))
        {
            throw AlreadyExists();
        }

        var profile = OrganizerProfile.Create(userId, details);
        _db.OrganizerProfiles.Add(profile);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Two simultaneous create requests: the unique index lets only one through.
            _db.Entry(profile).State = EntityState.Detached;
            if (await _db.OrganizerProfiles.AsNoTracking().AnyAsync(p => p.UserId == userId, cancellationToken))
            {
                throw AlreadyExists();
            }
            throw;
        }

        _logger.LogInformation("Organizer profile {OrganizerId} created for user {UserId}", profile.Id, userId);
        return ToOwnView(profile);
    }

    public async Task<OwnOrganizerProfile> UpdateAsync(
        Guid userId, OrganizerProfileDetails details, CancellationToken cancellationToken)
    {
        var profile = await _db.OrganizerProfiles.SingleOrDefaultAsync(p => p.UserId == userId, cancellationToken)
            ?? throw NotCreatedYet();

        profile.Update(details);
        await _db.SaveChangesAsync(cancellationToken);
        return ToOwnView(profile);
    }

    public async Task<PublicOrganizerProfile> GetPublicAsync(Guid organizerId, CancellationToken cancellationToken)
    {
        var profile = await (
                from p in _db.OrganizerProfiles.AsNoTracking()
                join u in _db.Users on p.UserId equals u.Id
                where p.Id == organizerId && u.Status == UserStatus.Active
                select p)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "Organizer not found.", ErrorType.NotFound);

        return ToPublicView(profile);
    }

    internal static PublicOrganizerProfile ToPublicView(OrganizerProfile p) => new(
        p.Id,
        p.DisplayName,
        p.Description,
        p.LogoUrl,
        p.PublicEmail,
        p.PublicPhone,
        p.WebsiteUrl,
        p.SocialLinks.Select(l => new SocialLinkView(l.Platform, l.Url)).ToList(),
        p.CreatedAtUtc);

    private static OwnOrganizerProfile ToOwnView(OrganizerProfile p) => new(ToPublicView(p), p.UpdatedAtUtc);

    private static DomainException NotCreatedYet() => new(
        ErrorCodes.OrganizerProfileNotFound,
        "You have not created an organizer profile yet.",
        ErrorType.NotFound);

    private static DomainException AlreadyExists() => new(
        ErrorCodes.OrganizerProfileExists,
        "You already have an organizer profile. Update it instead.",
        ErrorType.Conflict);
}
