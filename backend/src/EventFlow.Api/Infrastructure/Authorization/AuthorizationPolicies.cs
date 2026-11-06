using EventFlow.Domain.Identity;
using Microsoft.AspNetCore.Authorization;

namespace EventFlow.Api.Infrastructure.Authorization;

/// <summary>
/// Named authorization policies. Endpoints reference these names rather than raw roles, so a
/// rule (e.g. "admins must also have MFA") can change in one place.
/// </summary>
public static class AuthorizationPolicies
{
    /// <summary>Platform administrators (PRD §4.4). The role comes from the server-issued token only.</summary>
    public const string Admin = "Admin";

    public static void Configure(AuthorizationOptions options) =>
        options.AddPolicy(Admin, policy => policy
            .RequireAuthenticatedUser()
            .RequireRole(PlatformRoles.Admin));
}
