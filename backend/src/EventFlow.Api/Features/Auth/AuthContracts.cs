using EventFlow.Application.Identity;

namespace EventFlow.Api.Features.Auth;

/// <summary>Public view of the signed-in user. Never includes security fields such as hashes or stamps.</summary>
public sealed record UserResponse(Guid Id, string Email, string Name, bool EmailConfirmed, IReadOnlyList<string> Roles)
{
    public static UserResponse From(UserSummary user) =>
        new(user.Id, user.Email, user.Name, user.EmailConfirmed, user.Roles);
}

/// <summary>
/// Returned by sign-in and refresh. The refresh token is deliberately absent: it is set as an
/// HttpOnly cookie so page scripts never see it.
/// </summary>
public sealed record AuthResponse(
    string AccessToken,
    string TokenType,
    DateTimeOffset ExpiresAtUtc,
    int ExpiresIn,
    Guid SessionId,
    UserResponse User)
{
    public static AuthResponse From(LoginResult result, DateTimeOffset now) => new(
        result.AccessToken.Token,
        "Bearer",
        result.AccessToken.ExpiresAtUtc,
        (int)Math.Max(0, (result.AccessToken.ExpiresAtUtc - now).TotalSeconds),
        result.SessionId,
        UserResponse.From(result.User));
}
