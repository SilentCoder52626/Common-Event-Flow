using EventFlow.Application.Admin;
using EventFlow.Application.Common;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Identity;
using EventFlow.Infrastructure.Admin;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace EventFlow.UnitTests.Admin;

/// <summary>A super administrator deciding who the administrators are.</summary>
public sealed class RoleManagementTests : IAsyncDisposable
{
    private static readonly CancellationToken None = CancellationToken.None;
    private const string Reason = "Joining the support rota from Monday.";

    private readonly IdentityTestHost _host = new();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private AdminUserService Admin => new(_host.Db, _host.Get<IAuditTrail>(), _host.Clock, NullLogger<AdminUserService>.Instance);

    private sealed record People(Guid Owner, Guid Mira, Guid Asha);

    /// <summary>Owner is the super administrator, Mira an administrator, Asha a regular user.</summary>
    private async Task<People> PeopleAsync()
    {
        await _host.SeedAsync();
        var owner = (await _host.RegisterAsync("owner@example.com", name: "Olivia Owner")).Id;
        await _host.Roles.SetRoleAsync("owner@example.com", PlatformRoles.SuperAdmin, None);
        _host.Clock.Advance(TimeSpan.FromMinutes(1));
        var mira = (await _host.RegisterAsync("mira@example.com", name: "Mira Admin")).Id;
        await _host.Roles.SetRoleAsync("mira@example.com", PlatformRoles.Admin, None);
        _host.Clock.Advance(TimeSpan.FromMinutes(1));
        var asha = (await _host.RegisterAsync("asha@example.com")).Id;
        _host.CurrentUser.UserId = owner;
        return new People(owner, mira, asha);
    }

    private static async Task<DomainException> FailsAsync(Func<Task> act) => (await act.Should().ThrowAsync<DomainException>()).Which;

    [Fact]
    public async Task A_super_admin_makes_a_regular_user_an_administrator_and_back_with_reasons_on_record()
    {
        var p = await PeopleAsync();

        var promoted = await Admin.SetRoleAsync(p.Owner, p.Asha, PlatformRoles.Admin, Reason, None);
        _host.Clock.Advance(TimeSpan.FromMinutes(1));
        var demoted = await Admin.SetRoleAsync(p.Owner, p.Asha, PlatformRoles.User, "Left the support rota.", None);

        promoted.User.Role.Should().Be(PlatformRoles.Admin);
        demoted.User.Role.Should().Be(PlatformRoles.User);
        demoted.StatusHistory.Select(h => (h.Action, h.Role, h.Reason, h.ByName)).Should().Equal(
            (AuditActions.UserRoleChanged, PlatformRoles.User, "Left the support rota.", "Olivia Owner"),
            (AuditActions.UserRoleChanged, PlatformRoles.Admin, Reason, "Olivia Owner"));
        (await _host.Db.UserRoles.CountAsync(ur => ur.UserId == p.Asha)).Should().Be(1, "an account holds exactly one role");
        var entry = await _host.Db.AuditLog.AsNoTracking()
            .Where(a => a.Action == AuditActions.UserRoleChanged && a.EntityId == p.Asha).OrderBy(a => a.CreatedAtUtc).FirstAsync();
        entry.ActorUserId.Should().Be(p.Owner);
        entry.BeforeJson.Should().Contain("\"role\":\"User\"");
        entry.AfterJson.Should().Contain("\"role\":\"Admin\"").And.Contain(Reason);
    }

    [Fact]
    public async Task Only_a_super_admin_changes_roles_and_never_their_own_or_another_super_admins()
    {
        var p = await PeopleAsync();
        var second = (await _host.RegisterAsync("second@example.com")).Id;
        await _host.Roles.SetRoleAsync("second@example.com", PlatformRoles.SuperAdmin, None);

        (await FailsAsync(() => Admin.SetRoleAsync(p.Mira, p.Asha, PlatformRoles.Admin, Reason, None))).Code.Should().Be(ErrorCodes.Forbidden);
        (await FailsAsync(() => Admin.SetRoleAsync(p.Owner, p.Owner, PlatformRoles.User, Reason, None))).Message.Should().Contain("your own role");
        (await FailsAsync(() => Admin.SetRoleAsync(p.Owner, second, PlatformRoles.Admin, Reason, None))).Message.Should().Contain("operators");
        (await FailsAsync(() => Admin.SetRoleAsync(p.Owner, p.Asha, PlatformRoles.SuperAdmin, Reason, None))).Errors.Should().ContainKey("role");
        (await FailsAsync(() => Admin.SetRoleAsync(p.Owner, p.Asha, "Organizer", Reason, None))).Errors.Should().ContainKey("role");
        (await FailsAsync(() => Admin.SetRoleAsync(p.Owner, p.Asha, PlatformRoles.Admin, "promote", None))).Errors.Should().ContainKey("reason");
        (await FailsAsync(() => Admin.SetRoleAsync(p.Owner, p.Mira, PlatformRoles.Admin, Reason, None))).Message.Should().Be("This account is already an administrator.");
        (await FailsAsync(() => Admin.SetRoleAsync(p.Owner, Guid.NewGuid(), PlatformRoles.Admin, Reason, None))).Code.Should().Be(ErrorCodes.NotFound);
        (await _host.Db.AuditLog.CountAsync(a => a.Action == AuditActions.UserRoleChanged && (a.EntityId == p.Asha || a.EntityId == p.Owner))).Should().Be(1, "only the seeding of the owner");
    }

    [Fact]
    public async Task Suspended_accounts_are_reinstated_before_becoming_admins_and_closed_ones_stay_as_they_are()
    {
        var p = await PeopleAsync();
        await Admin.SetStatusAsync(p.Owner, p.Asha, UserStatus.Suspended, "Abusive messages to organizers.", None);

        (await FailsAsync(() => Admin.SetRoleAsync(p.Owner, p.Asha, PlatformRoles.Admin, Reason, None))).Message.Should().Contain("Reinstate it");
        var closed = (await _host.Users.FindByIdAsync(p.Mira.ToString()))!;
        closed.Status = UserStatus.Deactivated;
        await _host.Users.UpdateAsync(closed);
        (await FailsAsync(() => Admin.SetRoleAsync(p.Owner, p.Mira, PlatformRoles.User, Reason, None))).Message.Should().Contain("closed by its owner");
    }

    [Fact]
    public async Task Super_admins_may_suspend_administrators_but_nobody_suspends_a_super_admin()
    {
        var p = await PeopleAsync();
        var other = (await _host.RegisterAsync("ravi@example.com")).Id;
        await _host.Roles.SetRoleAsync("ravi@example.com", PlatformRoles.Admin, None);

        (await FailsAsync(() => Admin.SetStatusAsync(p.Mira, other, UserStatus.Suspended, Reason, None))).Code.Should().Be(ErrorCodes.Forbidden);
        (await Admin.SetStatusAsync(p.Owner, p.Mira, UserStatus.Suspended, Reason, None)).User.Status.Should().Be(UserStatus.Suspended);
        (await FailsAsync(() => Admin.SetStatusAsync(other, p.Owner, UserStatus.Suspended, Reason, None))).Message.Should().Contain("Super administrators");
    }

    [Fact]
    public async Task Accounts_can_be_listed_by_role()
    {
        await PeopleAsync();

        async Task<string[]> Names(string role) =>
            (await Admin.SearchAsync(new AdminUserQuery(Role: role), new PageRequest(), None)).Items.Select(u => $"{u.Name}:{u.Role}").ToArray();

        (await Names(PlatformRoles.User)).Should().Equal("Asha Rai:User");
        (await Names(PlatformRoles.Admin)).Should().Equal("Mira Admin:Admin");
        (await Names(PlatformRoles.SuperAdmin)).Should().Equal("Olivia Owner:SuperAdmin");
        (await FailsAsync(() => Admin.SearchAsync(new AdminUserQuery(Role: "Root"), new PageRequest(), None))).Errors.Should().ContainKey("role");
    }
}
