using EventFlow.Application.Admin;
using EventFlow.Application.Common;
using EventFlow.Application.Identity;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Identity;
using EventFlow.Infrastructure.Admin;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace EventFlow.UnitTests.Admin;

/// <summary>Administrators finding, suspending and reinstating accounts (Phase 9.4, FR-ADM-01).</summary>
public sealed class AdminUserTests : IAsyncDisposable
{
    private static readonly CancellationToken None = CancellationToken.None;
    private const string Reason = "Repeated chargebacks on several events.";

    private readonly IdentityTestHost _host = new();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private AdminUserService Admin => new(_host.Db, _host.Get<IAuditTrail>(), _host.Clock, NullLogger<AdminUserService>.Instance);

    private sealed record People(Guid Admin, Guid Asha, Guid Bikash);

    private async Task<People> PeopleAsync()
    {
        await _host.SeedAsync();
        var admin = (await _host.RegisterAsync("mira@example.com", name: "Mira Admin")).Id;
        await _host.Roles.GrantAsync("mira@example.com", PlatformRoles.Admin, None);
        _host.Clock.Advance(TimeSpan.FromMinutes(1));
        var asha = (await _host.RegisterAsync("asha@example.com")).Id;
        _host.Clock.Advance(TimeSpan.FromMinutes(1));
        var bikash = (await _host.RegisterAsync("bikash@example.com", name: "Bikash Thapa", confirmEmail: false)).Id;
        _host.CurrentUser.UserId = admin;
        return new People(admin, asha, bikash);
    }

    private static async Task<DomainException> FailsAsync(Func<Task> act) => (await act.Should().ThrowAsync<DomainException>()).Which;

    [Fact]
    public async Task Accounts_are_found_by_part_of_a_name_or_email_newest_first()
    {
        var p = await PeopleAsync();

        async Task<string[]> Names(AdminUserQuery q) => (await Admin.SearchAsync(q, new PageRequest(), None)).Items.Select(u => u.Name).ToArray();

        (await Names(new AdminUserQuery())).Should().Equal("Bikash Thapa", "Asha Rai", "Mira Admin");
        (await Names(new AdminUserQuery("THAPA"))).Should().Equal("Bikash Thapa");
        (await Names(new AdminUserQuery("asha@"))).Should().Equal("Asha Rai");
        (await Names(new AdminUserQuery("%"))).Should().BeEmpty("wildcards are matched literally");
        var page = await Admin.SearchAsync(new AdminUserQuery(), new PageRequest(1, 2), None);
        page.TotalCount.Should().Be(3);
        page.Items.Should().HaveCount(2);

        var mira = (await Admin.SearchAsync(new AdminUserQuery("mira"), new PageRequest(), None)).Items.Single();
        mira.Roles.Should().Equal(PlatformRoles.Admin);
        (await Admin.SearchAsync(new AdminUserQuery("bikash"), new PageRequest(), None)).Items.Single().EmailConfirmed.Should().BeFalse();
        (await FailsAsync(() => Admin.GetAsync(Guid.NewGuid(), None))).Code.Should().Be(ErrorCodes.NotFound);
        _ = p;
    }

    [Fact]
    public async Task Suspending_signs_the_person_out_everywhere_and_keeps_them_out_until_reinstated()
    {
        var p = await PeopleAsync();
        var phone = await _host.LoginAsync("asha@example.com");
        await _host.LoginAsync("asha@example.com");
        (await Admin.GetAsync(p.Asha, None)).ActiveSessions.Should().Be(2);

        var detail = await Admin.SetStatusAsync(p.Admin, p.Asha, UserStatus.Suspended, Reason, None);

        detail.User.Status.Should().Be(UserStatus.Suspended);
        detail.ActiveSessions.Should().Be(0);
        (await FailsAsync(() => _host.LoginAsync("asha@example.com"))).Code.Should().Be(ErrorCodes.AccountSuspended);
        var refresh = async () => await _host.Sessions.RefreshAsync(phone.RefreshToken.Token, ClientInfo.Unknown, None);
        await refresh.Should().ThrowAsync<DomainException>();

        _host.Clock.Advance(TimeSpan.FromHours(2));
        var back = await Admin.SetStatusAsync(p.Admin, p.Asha, UserStatus.Active, "Chargebacks were the bank's error.", None);

        back.User.Status.Should().Be(UserStatus.Active);
        (await _host.LoginAsync("asha@example.com")).User.Id.Should().Be(p.Asha);
        back.StatusHistory.Select(h => (h.Action, h.Reason, h.ByName)).Should().Equal(
            (AuditActions.UserReinstated, "Chargebacks were the bank's error.", "Mira Admin"),
            (AuditActions.UserSuspended, Reason, "Mira Admin"));
    }

    [Fact]
    public async Task Each_change_is_audited_with_its_reason_and_actor()
    {
        var p = await PeopleAsync();

        await Admin.SetStatusAsync(p.Admin, p.Bikash, UserStatus.Suspended, Reason, None);

        var entry = await _host.Db.AuditLog.AsNoTracking().SingleAsync(a => a.Action == AuditActions.UserSuspended);
        entry.Should().Match<EventFlow.Infrastructure.Audit.AuditEntry>(a => a.EntityId == p.Bikash && a.ActorUserId == p.Admin && a.EntityType == "User");
        entry.BeforeJson.Should().Contain("\"status\":\"Active\"");
        entry.AfterJson.Should().Contain("\"status\":\"Suspended\"").And.Contain(Reason);
    }

    [Fact]
    public async Task Some_changes_are_refused()
    {
        var p = await PeopleAsync();

        (await FailsAsync(() => Admin.SetStatusAsync(p.Admin, p.Asha, UserStatus.Suspended, "spam", None))).Errors.Should().ContainKey("reason");
        (await FailsAsync(() => Admin.SetStatusAsync(p.Admin, p.Asha, UserStatus.Deactivated, Reason, None))).Errors.Should().ContainKey("status");
        (await FailsAsync(() => Admin.SetStatusAsync(p.Admin, p.Admin, UserStatus.Suspended, Reason, None))).Message.Should().Contain("your own account");
        var other = (await _host.RegisterAsync("ravi@example.com", name: "Ravi Admin")).Id;
        await _host.Roles.GrantAsync("ravi@example.com", PlatformRoles.Admin, None);
        (await FailsAsync(() => Admin.SetStatusAsync(p.Admin, other, UserStatus.Suspended, Reason, None))).Message.Should().Contain("Administrators cannot be suspended");
        (await FailsAsync(() => Admin.SetStatusAsync(p.Admin, p.Asha, UserStatus.Active, Reason, None))).Message.Should().Be("This account is already active.");
        (await FailsAsync(() => Admin.SetStatusAsync(p.Admin, Guid.NewGuid(), UserStatus.Suspended, Reason, None))).Code.Should().Be(ErrorCodes.NotFound);

        var closed = (await _host.Users.FindByIdAsync(p.Bikash.ToString()))!;
        closed.Status = UserStatus.Deactivated;
        await _host.Users.UpdateAsync(closed);
        var deactivated = await FailsAsync(() => Admin.SetStatusAsync(p.Admin, p.Bikash, UserStatus.Suspended, Reason, None));
        deactivated.Code.Should().Be(ErrorCodes.Conflict);
        (await _host.Db.AuditLog.CountAsync(a => a.Action == AuditActions.UserSuspended)).Should().Be(0);
    }
}
