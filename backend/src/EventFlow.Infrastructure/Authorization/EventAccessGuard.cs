using System.Security.Claims;
using EventFlow.Application.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Infrastructure.Identity.Tokens;
using EventFlow.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Authorization;

public sealed class EventAccessGuard : IEventAccessGuard
{
    private readonly AppDbContext _db;
    private readonly IAuthorizationService _authorization;
    private readonly ILogger<EventAccessGuard> _logger;

    public EventAccessGuard(AppDbContext db, IAuthorizationService authorization, ILogger<EventAccessGuard> logger)
    {
        _db = db;
        _authorization = authorization;
        _logger = logger;
    }

    public async Task EnsureAsync(Guid userId, Guid eventId, EventOperation operation, CancellationToken cancellationToken)
    {
        var ownerUserId = await _db.Events.AsNoTracking()
            .Where(e => e.Id == eventId)
            .Select(e => (Guid?)e.OrganizerUserId)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "Event not found.", ErrorType.NotFound);

        var result = await _authorization.AuthorizeAsync(
            PrincipalFor(userId), new EventAccessResource(eventId, ownerUserId), new EventAccessRequirement(operation));

        if (!result.Succeeded)
        {
            // Probing other organizers' events is worth noticing.
            _logger.LogWarning("User {UserId} was refused {Operation} on event {EventId}", userId, operation, eventId);
            throw new DomainException(
                ErrorCodes.ForbiddenEventAccess,
                "You do not have permission to manage this event.",
                ErrorType.Forbidden);
        }
    }

    /// <summary>
    /// The services receive the already-authenticated user id; the handler works on a principal
    /// so it can later also read staff or role claims.
    /// </summary>
    private static ClaimsPrincipal PrincipalFor(Guid userId) => new(new ClaimsIdentity(
        [new Claim(JwtClaims.Subject, userId.ToString())],
        authenticationType: "EventFlow",
        nameType: JwtClaims.Name,
        roleType: JwtClaims.Role));
}
