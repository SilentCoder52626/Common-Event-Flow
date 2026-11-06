using System.Security.Claims;
using EventFlow.Application.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace EventFlow.Infrastructure.Identity.Tokens;

public interface IAccessTokenService
{
    /// <summary>Issues an access token for the user, tied to a session through the <c>sid</c> claim.</summary>
    AccessToken Create(ApplicationUser user, IEnumerable<string> roles, Guid sessionId);
}

/// <summary>
/// Issues signed, short-lived JWT access tokens. Tokens carry only identifiers and roles, never
/// sensitive personal data, because anyone holding the token can read its contents.
/// </summary>
public sealed class AccessTokenService : IAccessTokenService
{
    private readonly JwtOptions _options;
    private readonly TimeProvider _clock;
    private readonly JsonWebTokenHandler _handler = new();
    private readonly SigningCredentials _credentials;

    public AccessTokenService(IOptions<JwtOptions> options, TimeProvider clock)
    {
        _options = options.Value;
        _clock = clock;
        _credentials = new SigningCredentials(_options.CreateSigningKey(), SecurityAlgorithms.HmacSha256);
    }

    public AccessToken Create(ApplicationUser user, IEnumerable<string> roles, Guid sessionId)
    {
        ArgumentNullException.ThrowIfNull(user);

        var now = _clock.GetUtcNow();
        var expires = now.AddMinutes(_options.AccessTokenLifetimeMinutes);

        var claims = new List<Claim>
        {
            new(JwtClaims.Subject, user.Id.ToString()),
            new(JwtClaims.TokenId, Guid.NewGuid().ToString("N")),
            new(JwtClaims.SessionId, sessionId.ToString()),
            new(JwtClaims.Email, user.Email ?? string.Empty),
            new(JwtClaims.Name, user.Name),
        };
        claims.AddRange(roles.Distinct(StringComparer.Ordinal).Select(role => new Claim(JwtClaims.Role, role)));

        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            SigningCredentials = _credentials,
        });

        return new AccessToken(token, expires);
    }
}
