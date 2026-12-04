using EventFlow.Domain.Identity;
using EventFlow.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;

namespace EventFlow.Api.Infrastructure.Authorization;

/// <summary>
/// Named authorization policies. Endpoints reference these names rather than raw roles, so a
/// rule (e.g. "admins must also have MFA") can change in one place.
/// </summary>
public static class AuthorizationPolicies
{
    /// <summary>
    /// Platform administrators (PRD §4.4), super administrators included. The role is checked in
    /// the database on each request, not taken from the token, so removing it works at once.
    /// </summary>
    public const string Admin = "Admin";

    /// <summary>Super administrators only: deciding who the administrators are.</summary>
    public const string SuperAdmin = "SuperAdmin";

    public static void Configure(AuthorizationOptions options)
    {
        options.AddPolicy(Admin, policy => policy
            .RequireAuthenticatedUser()
            .AddRequirements(new PlatformRoleRequirement([.. PlatformRoles.Staff])));
        options.AddPolicy(SuperAdmin, policy => policy
            .RequireAuthenticatedUser()
            .AddRequirements(new PlatformRoleRequirement(PlatformRoles.SuperAdmin)));
    }
}
