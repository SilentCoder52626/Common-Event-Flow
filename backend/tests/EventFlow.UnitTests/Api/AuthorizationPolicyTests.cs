using System.Security.Claims;
using EventFlow.Api.Infrastructure.Authorization;
using EventFlow.Domain.Identity;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace EventFlow.UnitTests.Api;

/// <summary>Evaluates the real policy definitions with ASP.NET Core's authorization service.</summary>
public class AuthorizationPolicyTests
{
    private static readonly IAuthorizationService Authorization = new ServiceCollection()
        .AddLogging()
        .AddAuthorization(AuthorizationPolicies.Configure)
        .BuildServiceProvider()
        .GetRequiredService<IAuthorizationService>();

    // Same claim names as the API's token validation (role claim type "role").
    private static ClaimsPrincipal SignedIn(params string[] roles) => new(new ClaimsIdentity(
        roles.Select(r => new Claim("role", r)).Append(new Claim("sub", Guid.NewGuid().ToString())),
        authenticationType: "Bearer",
        nameType: "name",
        roleType: "role"));

    private static async Task<bool> AllowedAsync(ClaimsPrincipal user) =>
        (await Authorization.AuthorizeAsync(user, AuthorizationPolicies.Admin)).Succeeded;

    [Fact]
    public async Task Admins_pass_the_admin_policy()
        => (await AllowedAsync(SignedIn(PlatformRoles.Admin))).Should().BeTrue();

    [Fact]
    public async Task Signed_in_users_without_the_role_are_refused()
        => (await AllowedAsync(SignedIn())).Should().BeFalse();

    [Fact]
    public async Task Anonymous_users_are_refused_even_with_a_role_claim()
    {
        // An unauthenticated identity (no authentication type) must not pass, whatever claims it carries.
        var forged = new ClaimsPrincipal(new ClaimsIdentity([new Claim("role", PlatformRoles.Admin)]));

        (await AllowedAsync(forged)).Should().BeFalse();
    }

    [Theory]
    [InlineData("admin")]
    [InlineData("Administrator")]
    [InlineData("Admin ")]
    public async Task Look_alike_role_names_are_refused(string role)
        => (await AllowedAsync(SignedIn(role))).Should().BeFalse();
}
