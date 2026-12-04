using System.Security.Claims;
using EventFlow.Api.Infrastructure.Authorization;
using EventFlow.Domain.Identity;
using EventFlow.Infrastructure.Authorization;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace EventFlow.UnitTests.Api;

/// <summary>
/// Evaluates the real policy definitions with ASP.NET Core's authorization service and the real
/// role handler, which reads roles from the database rather than the token.
/// </summary>
public sealed class AuthorizationPolicyTests : IAsyncDisposable
{
    private static readonly CancellationToken None = CancellationToken.None;
    private readonly IdentityTestHost _host = new();
    private readonly ServiceProvider _authorization;

    public AuthorizationPolicyTests() =>
        _authorization = new ServiceCollection()
            .AddLogging()
            .AddAuthorization(AuthorizationPolicies.Configure)
            .AddScoped<IAuthorizationHandler>(_ => new PlatformRoleHandler(_host.Db))
            .BuildServiceProvider();

    public async ValueTask DisposeAsync()
    {
        await _authorization.DisposeAsync();
        await _host.DisposeAsync();
    }

    /// <summary>A bearer identity as the API builds it; <paramref name="claimedRoles"/> are what the token says.</summary>
    private static ClaimsPrincipal SignedIn(Guid userId, params string[] claimedRoles) => new(new ClaimsIdentity(
        claimedRoles.Select(r => new Claim("role", r)).Append(new Claim("sub", userId.ToString())),
        authenticationType: "Bearer",
        nameType: "name",
        roleType: "role"));

    private async Task<bool> AllowedAsync(ClaimsPrincipal user, string policy = AuthorizationPolicies.Admin)
    {
        await using var scope = _authorization.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, policy)).Succeeded;
    }

    private async Task<Guid> AccountAsync(string email, string role)
    {
        var id = (await _host.RegisterAsync(email)).Id;
        await _host.Roles.SetRoleAsync(email, role, None);
        return id;
    }

    [Fact]
    public async Task Admins_pass_the_admin_policy_but_not_the_super_admin_one()
    {
        await _host.SeedAsync();
        var admin = await AccountAsync("mira@example.com", PlatformRoles.Admin);

        (await AllowedAsync(SignedIn(admin, PlatformRoles.Admin))).Should().BeTrue();
        (await AllowedAsync(SignedIn(admin, PlatformRoles.Admin), AuthorizationPolicies.SuperAdmin)).Should().BeFalse();
    }

    [Fact]
    public async Task Super_admins_pass_both()
    {
        await _host.SeedAsync();
        var owner = await AccountAsync("owner@example.com", PlatformRoles.SuperAdmin);

        (await AllowedAsync(SignedIn(owner, PlatformRoles.SuperAdmin))).Should().BeTrue();
        (await AllowedAsync(SignedIn(owner, PlatformRoles.SuperAdmin), AuthorizationPolicies.SuperAdmin)).Should().BeTrue();
    }

    [Fact]
    public async Task Regular_users_are_refused_whatever_their_token_claims()
    {
        await _host.SeedAsync();
        var asha = (await _host.RegisterAsync()).Id;

        (await AllowedAsync(SignedIn(asha))).Should().BeFalse();
        (await AllowedAsync(SignedIn(asha, PlatformRoles.Admin, PlatformRoles.SuperAdmin))).Should().BeFalse();
        (await AllowedAsync(SignedIn(asha, PlatformRoles.SuperAdmin), AuthorizationPolicies.SuperAdmin)).Should().BeFalse();
    }

    [Fact]
    public async Task Removing_the_role_or_suspending_works_on_the_next_request_not_at_token_expiry()
    {
        await _host.SeedAsync();
        var admin = await AccountAsync("mira@example.com", PlatformRoles.Admin);
        var token = SignedIn(admin, PlatformRoles.Admin); // still says Admin until it expires
        (await AllowedAsync(token)).Should().BeTrue();

        await _host.Roles.SetRoleAsync("mira@example.com", PlatformRoles.User, None);
        (await AllowedAsync(token)).Should().BeFalse();

        await _host.Roles.SetRoleAsync("mira@example.com", PlatformRoles.Admin, None);
        var user = (await _host.Users.FindByIdAsync(admin.ToString()))!;
        user.Status = UserStatus.Suspended;
        await _host.Users.UpdateAsync(user);
        (await AllowedAsync(token)).Should().BeFalse();
    }

    [Fact]
    public async Task Anonymous_and_unknown_callers_are_refused()
    {
        await _host.SeedAsync();
        var forged = new ClaimsPrincipal(new ClaimsIdentity([new Claim("role", PlatformRoles.Admin)])); // not authenticated

        (await AllowedAsync(forged)).Should().BeFalse();
        (await AllowedAsync(SignedIn(Guid.NewGuid(), PlatformRoles.Admin))).Should().BeFalse();
    }
}
