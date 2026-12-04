using EventFlow.Api.Infrastructure.Cli;
using EventFlow.Application.Common;
using EventFlow.Domain.Identity;
using EventFlow.Infrastructure.Identity;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.UnitTests.Identity;

/// <summary>Seeding the first super administrator from configuration, and roles for accounts without one.</summary>
public sealed class PlatformSeederTests : IAsyncDisposable
{
    private static readonly CancellationToken None = CancellationToken.None;
    private const string Email = "superadmin@eventflow.local";
    private const string Password = "Ea7Strong-Seeded-Pass";

    private IdentityTestHost _host = new();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private async Task UseAsync(string? email = Email, string? password = Password)
    {
        await _host.DisposeAsync();
        _host = new IdentityTestHost(new Dictionary<string, string?>
        {
            ["SuperAdmin:Email"] = email,
            ["SuperAdmin:Name"] = "Platform Owner",
            ["SuperAdmin:Password"] = password,
        });
        await _host.SeedAsync();
    }

    private Task<SeedResult> SeedAsync() => _host.Get<PlatformSeeder>().SeedAsync(None);

    private async Task<string[]> RolesOfAsync(string email) =>
        [.. await _host.Users.GetRolesAsync((await _host.Users.FindByEmailAsync(email))!)];

    [Fact]
    public async Task Creates_the_super_admin_ready_to_sign_in_and_is_safe_to_run_again()
    {
        await UseAsync();

        (await SeedAsync()).SuperAdmin.Should().Be(SuperAdminSeedOutcome.Created);
        (await SeedAsync()).SuperAdmin.Should().Be(SuperAdminSeedOutcome.AlreadyInPlace);

        (await RolesOfAsync(Email)).Should().Equal(PlatformRoles.SuperAdmin);
        var login = await _host.LoginAsync(Email, Password);
        login.User.Roles.Should().Equal(PlatformRoles.SuperAdmin);
        login.User.Name.Should().Be("Platform Owner");
        (await _host.Users.Users.CountAsync(u => u.Email == Email)).Should().Be(1);
        var entry = await _host.Db.AuditLog.AsNoTracking().SingleAsync(a => a.Action == AuditActions.UserRoleChanged);
        entry.ActorUserId.Should().BeNull("the system did it");
        entry.AfterJson.Should().Contain("SuperAdmin").And.Contain("configuration");
    }

    [Fact]
    public async Task An_existing_account_is_promoted_and_keeps_its_password()
    {
        await UseAsync(password: "CHANGE_ME");
        await _host.RegisterAsync(Email, confirmEmail: false);

        (await SeedAsync()).SuperAdmin.Should().Be(SuperAdminSeedOutcome.Promoted);

        (await RolesOfAsync(Email)).Should().Equal(PlatformRoles.SuperAdmin);
        (await _host.LoginAsync(Email, IdentityTestHost.ValidPassword)).User.EmailConfirmed.Should().BeTrue();
    }

    [Theory]
    [InlineData("CHANGE_ME")]
    [InlineData("")]
    [InlineData(null)]
    public async Task A_placeholder_or_missing_password_is_never_used(string? password)
    {
        await UseAsync(password: password);

        (await SeedAsync()).SuperAdmin.Should().Be(SuperAdminSeedOutcome.MissingPassword);
        (await _host.Users.FindByEmailAsync(Email)).Should().BeNull();
    }

    [Fact]
    public async Task A_weak_password_is_refused_by_the_normal_rules()
    {
        await UseAsync(password: "short");

        var result = await SeedAsync();

        result.SuperAdmin.Should().Be(SuperAdminSeedOutcome.Rejected);
        result.Problems.Should().NotBeEmpty().And.NotContain(p => p.Contains("short"), "the password itself is never echoed");
        (await _host.Users.FindByEmailAsync(Email)).Should().BeNull();
    }

    [Fact]
    public async Task Nothing_configured_means_no_super_admin()
    {
        await UseAsync(email: "");

        (await SeedAsync()).SuperAdmin.Should().Be(SuperAdminSeedOutcome.NotConfigured);
    }

    [Fact]
    public async Task Accounts_without_a_role_become_regular_users()
    {
        await UseAsync(email: "");
        var orphan = new ApplicationUser { UserName = "old@example.com", Email = "old@example.com", Name = "Old Account" };
        (await _host.Users.CreateAsync(orphan, IdentityTestHost.ValidPassword)).Succeeded.Should().BeTrue();
        await _host.RegisterAsync();

        (await SeedAsync()).AccountsGivenUserRole.Should().Be(1);
        (await SeedAsync()).AccountsGivenUserRole.Should().Be(0);
        (await RolesOfAsync("old@example.com")).Should().Equal(PlatformRoles.User);
    }

    [Fact]
    public async Task The_operator_commands_seed_and_set_roles()
    {
        await UseAsync();
        await _host.RegisterAsync();

        (await OperatorCommands.RunAsync(["seed"], _host.Services)).Should().Be(0);
        (await OperatorCommands.RunAsync(["set-role", "asha@example.com", "Admin"], _host.Services)).Should().Be(0);
        (await RolesOfAsync("asha@example.com")).Should().Equal(PlatformRoles.Admin);
        (await OperatorCommands.RunAsync(["grant-admin", Email], _host.Services)).Should().Be(0);
        (await RolesOfAsync(Email)).Should().Equal([PlatformRoles.SuperAdmin], "granting never lowers a role");
        (await OperatorCommands.RunAsync(["set-role", "asha@example.com", "Root"], _host.Services)).Should().Be(1);
        (await OperatorCommands.RunAsync(["set-role", "asha@example.com"], _host.Services)).Should().Be(2);
        (await OperatorCommands.RunAsync(["seed", "extra"], _host.Services)).Should().Be(2);
    }

    [Fact]
    public async Task Seeding_with_a_missing_password_reports_failure_to_the_operator()
    {
        await UseAsync(password: "CHANGE_ME");

        (await OperatorCommands.RunAsync(["seed"], _host.Services)).Should().Be(1);
    }
}
