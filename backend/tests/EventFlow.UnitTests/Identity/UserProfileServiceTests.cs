using EventFlow.Api.Infrastructure.Cli;
using EventFlow.Application.Identity;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Identity;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.IdentityModel.JsonWebTokens;

namespace EventFlow.UnitTests.Identity;

public sealed class UserProfileServiceTests : IAsyncDisposable
{
    private const string Email = "asha@example.com";

    private readonly IdentityTestHost _host = new();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private async Task<Guid> RegisterAsync(string email = Email) => (await _host.RegisterAsync(email)).Id;

    private static async Task<DomainException> FailsAsync(Func<Task> act) =>
        (await act.Should().ThrowAsync<DomainException>()).Which;

    // ---- Profile -----------------------------------------------------------------------------

    [Fact]
    public async Task Get_returns_the_current_profile()
    {
        var id = await RegisterAsync();

        var profile = await _host.Profiles.GetAsync(id, CancellationToken.None);

        profile.Id.Should().Be(id);
        profile.Email.Should().Be(Email);
        profile.Name.Should().Be("Asha Rai");
        profile.EmailConfirmed.Should().BeTrue();
        profile.PhoneNumber.Should().BeNull();
        profile.Roles.Should().BeEmpty();
        profile.CreatedAtUtc.Should().Be(_host.Clock.Now);
    }

    [Fact]
    public async Task Update_trims_values_and_changes_only_name_and_phone()
    {
        var id = await RegisterAsync();

        var updated = await _host.Profiles.UpdateAsync(
            id, new UpdateProfileCommand("  Asha K. Rai  ", " +977 980-1234567 "), CancellationToken.None);

        updated.Name.Should().Be("Asha K. Rai");
        updated.PhoneNumber.Should().Be("+977 980-1234567");
        updated.Email.Should().Be(Email);
        (await _host.Profiles.GetAsync(id, CancellationToken.None)).Should().BeEquivalentTo(updated);
    }

    [Fact]
    public async Task Changing_the_phone_number_clears_its_confirmation_and_blank_removes_it()
    {
        var id = await RegisterAsync();
        await _host.Profiles.UpdateAsync(id, new UpdateProfileCommand("Asha", "+9779801234567"), CancellationToken.None);
        var user = (await _host.Users.FindByIdAsync(id.ToString()))!;
        user.PhoneNumberConfirmed = true;
        await _host.Users.UpdateAsync(user);

        await _host.Profiles.UpdateAsync(id, new UpdateProfileCommand("Asha", "+9779807654321"), CancellationToken.None);
        (await _host.Users.FindByIdAsync(id.ToString()))!.PhoneNumberConfirmed.Should().BeFalse();

        var cleared = await _host.Profiles.UpdateAsync(id, new UpdateProfileCommand("Asha", "   "), CancellationToken.None);
        cleared.PhoneNumber.Should().BeNull();
    }

    [Fact]
    public async Task Keeping_the_same_phone_number_keeps_its_confirmation()
    {
        var id = await RegisterAsync();
        await _host.Profiles.UpdateAsync(id, new UpdateProfileCommand("Asha", "+9779801234567"), CancellationToken.None);
        var user = (await _host.Users.FindByIdAsync(id.ToString()))!;
        user.PhoneNumberConfirmed = true;
        await _host.Users.UpdateAsync(user);

        await _host.Profiles.UpdateAsync(id, new UpdateProfileCommand("Asha Rai", "+9779801234567"), CancellationToken.None);

        (await _host.Users.FindByIdAsync(id.ToString()))!.PhoneNumberConfirmed.Should().BeTrue();
    }

    [Theory]
    [InlineData(UserStatus.Suspended)]
    [InlineData(UserStatus.Deactivated)]
    public async Task Inactive_accounts_are_treated_as_signed_out(UserStatus status)
    {
        var id = await RegisterAsync();
        var user = (await _host.Users.FindByIdAsync(id.ToString()))!;
        user.Status = status;
        await _host.Users.UpdateAsync(user);

        (await FailsAsync(() => _host.Profiles.GetAsync(id, CancellationToken.None))).Type.Should().Be(ErrorType.Unauthorized);
        (await FailsAsync(() => _host.Profiles.UpdateAsync(id, new UpdateProfileCommand("X", null), CancellationToken.None)))
            .Code.Should().Be(ErrorCodes.Unauthenticated);
    }

    [Fact]
    public async Task Unknown_users_are_treated_as_signed_out()
        => (await FailsAsync(() => _host.Profiles.GetAsync(Guid.NewGuid(), CancellationToken.None)))
            .Code.Should().Be(ErrorCodes.Unauthenticated);

    // ---- Roles -------------------------------------------------------------------------------

    [Fact]
    public async Task Granting_admin_puts_the_role_in_the_profile_and_the_next_token()
    {
        await _host.SeedAsync();
        var id = await RegisterAsync();

        (await _host.Roles.GrantAsync(" ASHA@example.com ", PlatformRoles.Admin, CancellationToken.None)).Should().BeTrue();

        (await _host.Profiles.GetAsync(id, CancellationToken.None)).Roles.Should().Equal(PlatformRoles.Admin);
        var token = new JsonWebToken((await _host.LoginAsync(Email)).AccessToken.Token);
        token.Claims.Where(c => c.Type == "role").Select(c => c.Value).Should().Equal(PlatformRoles.Admin);
    }

    [Fact]
    public async Task Grant_and_revoke_are_idempotent()
    {
        await _host.SeedAsync();
        var id = await RegisterAsync();

        (await _host.Roles.GrantAsync(Email, PlatformRoles.Admin, CancellationToken.None)).Should().BeTrue();
        (await _host.Roles.GrantAsync(Email, PlatformRoles.Admin, CancellationToken.None)).Should().BeFalse();
        (await _host.Roles.RevokeAsync(Email, PlatformRoles.Admin, CancellationToken.None)).Should().BeTrue();
        (await _host.Roles.RevokeAsync(Email, PlatformRoles.Admin, CancellationToken.None)).Should().BeFalse();

        (await _host.Profiles.GetAsync(id, CancellationToken.None)).Roles.Should().Equal([PlatformRoles.User], "revoking goes back to a regular user");
    }

    [Fact]
    public async Task Role_changes_reach_existing_sessions_on_their_next_refresh()
    {
        await _host.SeedAsync();
        await RegisterAsync();
        var login = await _host.LoginAsync(Email);
        await _host.Roles.GrantAsync(Email, PlatformRoles.Admin, CancellationToken.None);

        var refreshed = await _host.Sessions.RefreshAsync(login.RefreshToken.Token, ClientInfo.Unknown, CancellationToken.None);

        refreshed.User.Roles.Should().Equal(PlatformRoles.Admin);
    }

    [Fact]
    public async Task Unknown_emails_and_roles_are_rejected()
    {
        await _host.SeedAsync();
        await RegisterAsync();

        (await FailsAsync(() => _host.Roles.GrantAsync("nobody@example.com", PlatformRoles.Admin, CancellationToken.None)))
            .Type.Should().Be(ErrorType.NotFound);
        (await FailsAsync(() => _host.Roles.GrantAsync(Email, "SuperUser", CancellationToken.None)))
            .Type.Should().Be(ErrorType.Validation);
    }

    // ---- Operator CLI ------------------------------------------------------------------------

    [Fact]
    public async Task Cli_grant_admin_promotes_the_user_and_reports_success()
    {
        await _host.SeedAsync();
        var id = await RegisterAsync();

        var exitCode = await OperatorCommands.RunAsync(["grant-admin", Email], _host.Services);

        exitCode.Should().Be(0);
        (await _host.Profiles.GetAsync(id, CancellationToken.None)).Roles.Should().Equal(PlatformRoles.Admin);
        (await OperatorCommands.RunAsync(["revoke-admin", Email], _host.Services)).Should().Be(0);
        (await _host.Profiles.GetAsync(id, CancellationToken.None)).Roles.Should().Equal(PlatformRoles.User);
    }

    [Fact]
    public async Task Cli_reports_bad_usage_and_unknown_accounts_with_exit_codes()
    {
        await _host.SeedAsync();

        (await OperatorCommands.RunAsync(["grant-admin"], _host.Services)).Should().Be(2);
        (await OperatorCommands.RunAsync(["grant-admin", "nobody@example.com"], _host.Services)).Should().Be(1);
    }

    [Theory]
    [InlineData(new[] { "grant-admin", "x@y.z" }, true)]
    [InlineData(new[] { "revoke-admin" }, true)]
    [InlineData(new[] { "--urls", "http://localhost:5000" }, false)]
    [InlineData(new string[0], false)]
    public void Only_known_commands_bypass_the_web_server(string[] args, bool isCommand)
        => OperatorCommands.IsCommand(args).Should().Be(isCommand);
}
