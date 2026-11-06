using EventFlow.Application.Identity;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Identity;
using EventFlow.Infrastructure.Identity.Tokens;
using EventFlow.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Identity.Sessions;

public sealed class SessionService : ISessionService
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IAccessTokenService _accessTokens;
    private readonly UserSessionOptions _options;
    private readonly TimeProvider _clock;
    private readonly ILogger<SessionService> _logger;

    public SessionService(
        AppDbContext db,
        UserManager<ApplicationUser> users,
        IAccessTokenService accessTokens,
        IOptions<UserSessionOptions> options,
        TimeProvider clock,
        ILogger<SessionService> logger)
    {
        _db = db;
        _users = users;
        _accessTokens = accessTokens;
        _options = options.Value;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>Starts a session after a successful sign-in and issues its first tokens.</summary>
    internal async Task<LoginResult> StartAsync(
        ApplicationUser user, IList<string> roles, ClientInfo client, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        await EnforceSessionLimitAsync(user.Id, now, cancellationToken);

        var session = new UserSession
        {
            UserId = user.Id,
            CreatedAtUtc = now,
            LastUsedAtUtc = now,
            ExpiresAtUtc = now.AddDays(_options.SessionMaxLifetimeDays),
        };
        ApplyClient(session, client);
        _db.UserSessions.Add(session);

        var (refreshToken, rawToken) = NewRefreshToken(session, now);
        _db.RefreshTokens.Add(refreshToken);
        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Session {SessionId} started for user {UserId}", session.Id, user.Id);
        return BuildResult(user, roles, session, refreshToken, rawToken);
    }

    public async Task<LoginResult> RefreshAsync(string refreshToken, ClientInfo client, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            throw InvalidRefreshToken();
        }

        var now = _clock.GetUtcNow();
        var hash = RefreshTokenGenerator.Hash(refreshToken);
        var token = await _db.RefreshTokens
            .Include(t => t.Session)
            .SingleOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);

        if (token is null)
        {
            throw InvalidRefreshToken();
        }

        var session = token.Session;

        if (token.ConsumedAtUtc is { } consumedAt)
        {
            if (now - consumedAt <= TimeSpan.FromSeconds(_options.ReuseGraceSeconds))
            {
                // Rotated moments ago, typically by another tab sharing the same cookie. The browser
                // probably already holds the newer token, so the client should retry, not sign out.
                throw RecentlyRotated();
            }

            if (session.RevokedAtUtc is null)
            {
                // An already-rotated token came back: either the user or an attacker holds a copy.
                // Ending the session stops whichever of them holds the newer token too.
                session.Revoke(now, SessionRevocationReason.RefreshTokenReuse);
                await _db.SaveChangesAsync(cancellationToken);
                _logger.LogWarning(
                    "Refresh token reuse detected; session {SessionId} of user {UserId} revoked",
                    session.Id, session.UserId);
            }
            throw InvalidRefreshToken();
        }

        if (!session.IsActiveAt(now) || token.ExpiresAtUtc <= now)
        {
            throw InvalidRefreshToken();
        }

        var user = await _users.FindByIdAsync(session.UserId.ToString());
        if (user is null || user.Status != UserStatus.Active)
        {
            session.Revoke(now, SessionRevocationReason.AccountInactive);
            await _db.SaveChangesAsync(cancellationToken);
            throw user?.Status == UserStatus.Suspended
                ? new DomainException(ErrorCodes.AccountSuspended, "This account has been suspended. Contact support for help.", ErrorType.Forbidden)
                : InvalidRefreshToken();
        }

        var (next, rawNext) = NewRefreshToken(session, now);
        token.ConsumedAtUtc = now;
        token.ReplacedByTokenId = next.Id;
        session.LastUsedAtUtc = now;
        ApplyClient(session, client);
        _db.RefreshTokens.Add(next);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request consumed this token a moment earlier; that request won.
            throw RecentlyRotated();
        }

        var roles = await _users.GetRolesAsync(user);
        return BuildResult(user, roles, session, next, rawNext);
    }

    public async Task SignOutAsync(string? refreshToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return;
        }

        var hash = RefreshTokenGenerator.Hash(refreshToken);
        var session = await _db.RefreshTokens
            .Where(t => t.TokenHash == hash)
            .Select(t => t.Session)
            .SingleOrDefaultAsync(cancellationToken);

        if (session is null || session.RevokedAtUtc is not null)
        {
            return;
        }

        session.Revoke(_clock.GetUtcNow(), SessionRevocationReason.SignedOut);
        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Session {SessionId} signed out", session.Id);
    }

    public async Task<IReadOnlyList<SessionSummary>> ListActiveAsync(
        Guid userId, Guid? currentSessionId, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var sessions = await ActiveSessions(userId, now)
            .OrderByDescending(s => s.LastUsedAtUtc)
            .ToListAsync(cancellationToken);

        return sessions
            .Select(s => new SessionSummary(
                s.Id, s.CreatedAtUtc, s.LastUsedAtUtc, s.ExpiresAtUtc, s.UserAgent, s.IpAddress, s.Id == currentSessionId))
            .ToList();
    }

    public async Task RevokeAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken)
    {
        // Filtering by owner means another user's session id behaves exactly like a missing one,
        // so session ids cannot be probed (PRD §4.6).
        var session = await _db.UserSessions
            .SingleOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "Session not found.", ErrorType.NotFound);

        session.Revoke(_clock.GetUtcNow(), SessionRevocationReason.RevokedByUser);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public Task<int> RevokeAllAsync(Guid userId, Guid? exceptSessionId, CancellationToken cancellationToken) =>
        RevokeAllAsync(userId, exceptSessionId, SessionRevocationReason.RevokedByUser, cancellationToken);

    internal async Task<int> RevokeAllAsync(
        Guid userId, Guid? exceptSessionId, SessionRevocationReason reason, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var sessions = await _db.UserSessions
            .Where(s => s.UserId == userId && s.RevokedAtUtc == null && s.Id != exceptSessionId)
            .ToListAsync(cancellationToken);

        sessions.ForEach(s => s.Revoke(now, reason));
        await _db.SaveChangesAsync(cancellationToken);
        return sessions.Count;
    }

    /// <summary>Sessions that can still be refreshed: not revoked, not expired, with a live token.</summary>
    private IQueryable<UserSession> ActiveSessions(Guid userId, DateTimeOffset now) => _db.UserSessions
        .Where(s => s.UserId == userId && s.RevokedAtUtc == null && s.ExpiresAtUtc > now)
        .Where(s => s.RefreshTokens.Any(t => t.ConsumedAtUtc == null && t.ExpiresAtUtc > now));

    private async Task EnforceSessionLimitAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var active = await ActiveSessions(userId, now)
            .OrderBy(s => s.LastUsedAtUtc)
            .ToListAsync(cancellationToken);

        // Make room for the new session by ending the least recently used ones.
        foreach (var session in active.Take(Math.Max(0, active.Count - _options.MaxActiveSessionsPerUser + 1)))
        {
            session.Revoke(now, SessionRevocationReason.SessionLimitReached);
        }
    }

    private (RefreshToken Entity, string RawValue) NewRefreshToken(UserSession session, DateTimeOffset now)
    {
        var raw = RefreshTokenGenerator.NewToken();
        var slidingExpiry = now.AddDays(_options.RefreshTokenLifetimeDays);
        var entity = new RefreshToken
        {
            SessionId = session.Id,
            TokenHash = RefreshTokenGenerator.Hash(raw),
            CreatedAtUtc = now,
            // Refreshing slides the expiry forward, but never past the session's absolute end.
            ExpiresAtUtc = slidingExpiry < session.ExpiresAtUtc ? slidingExpiry : session.ExpiresAtUtc,
        };
        return (entity, raw);
    }

    private LoginResult BuildResult(
        ApplicationUser user, IList<string> roles, UserSession session, RefreshToken refreshToken, string rawToken)
    {
        var accessToken = _accessTokens.Create(user, roles, session.Id);
        return new LoginResult(
            accessToken,
            new IssuedRefreshToken(rawToken, refreshToken.ExpiresAtUtc),
            session.Id,
            UserSummaries.From(user, roles));
    }

    private static void ApplyClient(UserSession session, ClientInfo client)
    {
        session.UserAgent = Truncate(client.UserAgent, UserSession.UserAgentMaxLength);
        session.IpAddress = Truncate(client.IpAddress, UserSession.IpAddressMaxLength);
    }

    private static string? Truncate(string? value, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Length <= maxLength ? value : value[..maxLength];

    private static DomainException RecentlyRotated() => new(
        ErrorCodes.RefreshTokenRotated,
        "This session was refreshed by another tab. Retry with the current cookie.",
        ErrorType.Unauthorized);

    private static DomainException InvalidRefreshToken() =>
        new(ErrorCodes.InvalidRefreshToken, "Your session has ended. Please sign in again.", ErrorType.Unauthorized);
}
