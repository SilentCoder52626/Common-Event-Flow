using EventFlow.Application.Identity;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Identity;
using EventFlow.Infrastructure.Identity.Sessions;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;

namespace EventFlow.UnitTests.Identity;

public sealed class SessionServiceTests : IAsyncDisposable
{
    private static readonly ClientInfo Browser = new("Mozilla/5.0 (Macintosh) Firefox/140.0", "203.0.113.7");

    private readonly IdentityTestHost _host = new(new Dictionary<string, string?>
    {
        ["Sessions:MaxActiveSessionsPerUser"] = "3",
    });

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private ISessionService Sessions => _host.Sessions;

    private async Task<LoginResult> SignInAsync(string email = "asha@example.com", ClientInfo? client = null)
    {
        if (await _host.Users.FindByEmailAsync(email) is null)
        {
            await _host.RegisterAsync(email);
        }
        return await _host.LoginAsync(email, client: client ?? Browser);
    }

    private Task<LoginResult> RefreshAsync(string token) => Sessions.RefreshAsync(token, Browser, CancellationToken.None);

    private async Task<DomainException> RefreshFailsAsync(string token)
    {
        var act = () => RefreshAsync(token);
        return (await act.Should().ThrowAsync<DomainException>()).Which;
    }

    private async Task<UserSession> LoadSessionAsync(Guid id)
    {
        await using var scope = _host.NewScope();
        return await scope.ServiceProvider.GetRequiredService<EventFlow.Infrastructure.Persistence.AppDbContext>()
            .UserSessions.AsNoTracking().SingleAsync(s => s.Id == id);
    }

    // ---- Sign-in -----------------------------------------------------------------------------

    [Fact]
    public async Task Sign_in_starts_a_session_and_stores_only_the_token_hash()
    {
        var login = await SignInAsync();

        var stored = await _host.Db.RefreshTokens.SingleAsync();
        stored.TokenHash.Should().Be(RefreshTokenGenerator.Hash(login.RefreshToken.Token))
            .And.NotBe(login.RefreshToken.Token);
        stored.SessionId.Should().Be(login.SessionId);

        var session = await LoadSessionAsync(login.SessionId);
        session.UserAgent.Should().Be(Browser.UserAgent);
        session.IpAddress.Should().Be(Browser.IpAddress);
        session.ExpiresAtUtc.Should().Be(_host.Clock.Now.AddDays(30));
        login.RefreshToken.ExpiresAtUtc.Should().Be(_host.Clock.Now.AddDays(14));
    }

    [Fact]
    public async Task Access_token_is_bound_to_the_session()
    {
        var login = await SignInAsync();

        new JsonWebToken(login.AccessToken.Token).GetClaim("sid").Value.Should().Be(login.SessionId.ToString());
    }

    // ---- Rotation ----------------------------------------------------------------------------

    [Fact]
    public async Task Refresh_rotates_the_token_and_the_old_one_is_rejected()
    {
        var login = await SignInAsync();

        var refreshed = await RefreshAsync(login.RefreshToken.Token);

        refreshed.RefreshToken.Token.Should().NotBe(login.RefreshToken.Token);
        refreshed.SessionId.Should().Be(login.SessionId);
        refreshed.User.Id.Should().Be(login.User.Id);
        (await RefreshFailsAsync(login.RefreshToken.Token)).Code.Should().Be(ErrorCodes.RefreshTokenRotated);
        _host.Clock.Advance(TimeSpan.FromMinutes(1));
        (await RefreshFailsAsync(login.RefreshToken.Token)).Code.Should().Be(ErrorCodes.InvalidRefreshToken);
    }

    [Fact]
    public async Task A_chain_of_refreshes_keeps_working()
    {
        var token = (await SignInAsync()).RefreshToken.Token;

        for (var i = 0; i < 5; i++)
        {
            _host.Clock.Advance(TimeSpan.FromHours(1));
            token = (await RefreshAsync(token)).RefreshToken.Token;
        }

        (await _host.Db.RefreshTokens.CountAsync()).Should().Be(6);
    }

    [Fact]
    public async Task Reusing_a_rotated_token_after_the_grace_window_revokes_the_whole_session()
    {
        var login = await SignInAsync();
        var current = (await RefreshAsync(login.RefreshToken.Token)).RefreshToken.Token;
        _host.Clock.Advance(TimeSpan.FromSeconds(31));

        await RefreshFailsAsync(login.RefreshToken.Token); // the stolen copy

        (await RefreshFailsAsync(current)).Code.Should().Be(ErrorCodes.InvalidRefreshToken);
        (await LoadSessionAsync(login.SessionId)).RevokedReason.Should().Be(SessionRevocationReason.RefreshTokenReuse);
    }

    [Fact]
    public async Task Reuse_within_the_grace_window_is_rejected_but_keeps_the_session()
    {
        var login = await SignInAsync();
        var current = (await RefreshAsync(login.RefreshToken.Token)).RefreshToken.Token;
        _host.Clock.Advance(TimeSpan.FromSeconds(5)); // e.g. a second browser tab racing

        (await RefreshFailsAsync(login.RefreshToken.Token)).Code.Should().Be(ErrorCodes.RefreshTokenRotated,
            "the client should retry with the newer cookie, not sign the user out");

        (await RefreshAsync(current)).SessionId.Should().Be(login.SessionId);
    }

    [Fact]
    public async Task Two_simultaneous_refreshes_with_the_same_token_cannot_both_succeed()
    {
        var token = (await SignInAsync()).RefreshToken.Token;
        await using var first = _host.NewScope();
        await using var second = _host.NewScope();

        var outcomes = new List<bool>();
        foreach (var scope in new[] { first, second })
        {
            try
            {
                await scope.ServiceProvider.GetRequiredService<ISessionService>()
                    .RefreshAsync(token, Browser, CancellationToken.None);
                outcomes.Add(true);
            }
            catch (DomainException e) when (e.Code == ErrorCodes.RefreshTokenRotated)
            {
                outcomes.Add(false);
            }
        }

        outcomes.Should().Equal(true, false);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-real-token")]
    public async Task Unknown_or_empty_tokens_are_rejected(string token)
        => (await RefreshFailsAsync(token)).Type.Should().Be(ErrorType.Unauthorized);

    // ---- Expiry ------------------------------------------------------------------------------

    [Fact]
    public async Task An_unused_refresh_token_expires()
    {
        var login = await SignInAsync();
        _host.Clock.Advance(TimeSpan.FromDays(14).Add(TimeSpan.FromSeconds(1)));

        (await RefreshFailsAsync(login.RefreshToken.Token)).Code.Should().Be(ErrorCodes.InvalidRefreshToken);
    }

    [Fact]
    public async Task Refreshing_never_extends_a_session_past_its_absolute_lifetime()
    {
        var token = (await SignInAsync()).RefreshToken.Token;

        _host.Clock.Advance(TimeSpan.FromDays(10));
        token = (await RefreshAsync(token)).RefreshToken.Token;
        _host.Clock.Advance(TimeSpan.FromDays(10));
        var atDay20 = await RefreshAsync(token);

        atDay20.RefreshToken.ExpiresAtUtc.Should().Be(_host.Clock.Now.AddDays(10), "capped at the 30-day session end");

        _host.Clock.Advance(TimeSpan.FromDays(10).Add(TimeSpan.FromSeconds(1)));
        await RefreshFailsAsync(atDay20.RefreshToken.Token);
    }

    // ---- Account status ----------------------------------------------------------------------

    [Fact]
    public async Task Suspended_users_cannot_refresh_and_their_session_ends()
    {
        var login = await SignInAsync();
        var user = (await _host.Users.FindByIdAsync(login.User.Id.ToString()))!;
        user.Status = UserStatus.Suspended;
        await _host.Users.UpdateAsync(user);

        (await RefreshFailsAsync(login.RefreshToken.Token)).Code.Should().Be(ErrorCodes.AccountSuspended);
        (await LoadSessionAsync(login.SessionId)).RevokedReason.Should().Be(SessionRevocationReason.AccountInactive);
    }

    // ---- Sign-out and revocation ------------------------------------------------------------

    [Fact]
    public async Task Sign_out_ends_the_session()
    {
        var login = await SignInAsync();

        await Sessions.SignOutAsync(login.RefreshToken.Token, CancellationToken.None);

        await RefreshFailsAsync(login.RefreshToken.Token);
        (await LoadSessionAsync(login.SessionId)).RevokedReason.Should().Be(SessionRevocationReason.SignedOut);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("unknown-token")]
    public async Task Sign_out_without_a_valid_token_is_a_no_op(string? token)
    {
        var act = () => Sessions.SignOutAsync(token, CancellationToken.None);
        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Session_list_shows_only_my_active_sessions_and_marks_the_current_one()
    {
        var phone = await SignInAsync(client: new ClientInfo("iPhone Safari", "198.51.100.2"));
        _host.Clock.Advance(TimeSpan.FromMinutes(5));
        var laptop = await SignInAsync();
        var signedOut = await SignInAsync();
        await Sessions.SignOutAsync(signedOut.RefreshToken.Token, CancellationToken.None);
        await SignInAsync("someone-else@example.com");

        var list = await Sessions.ListActiveAsync(laptop.User.Id, laptop.SessionId, CancellationToken.None);

        list.Select(s => s.Id).Should().BeEquivalentTo([laptop.SessionId, phone.SessionId]);
        list.Single(s => s.IsCurrent).Id.Should().Be(laptop.SessionId);
        list.Single(s => s.Id == phone.SessionId).UserAgent.Should().Be("iPhone Safari");
    }

    [Fact]
    public async Task Revoking_my_session_stops_its_refresh_token()
    {
        var login = await SignInAsync();

        await Sessions.RevokeAsync(login.User.Id, login.SessionId, CancellationToken.None);

        await RefreshFailsAsync(login.RefreshToken.Token);
    }

    [Fact]
    public async Task Another_users_session_cannot_be_revoked_and_looks_missing()
    {
        var victim = await SignInAsync("victim@example.com");
        var attacker = await SignInAsync("attacker@example.com");

        var act = () => Sessions.RevokeAsync(attacker.User.Id, victim.SessionId, CancellationToken.None);

        (await act.Should().ThrowAsync<DomainException>()).Which.Type.Should().Be(ErrorType.NotFound);
        (await RefreshAsync(victim.RefreshToken.Token)).SessionId.Should().Be(victim.SessionId);
    }

    [Fact]
    public async Task Revoke_all_can_keep_the_current_session()
    {
        var current = await SignInAsync();
        var other1 = await SignInAsync();
        var other2 = await SignInAsync();

        var revoked = await Sessions.RevokeAllAsync(current.User.Id, current.SessionId, CancellationToken.None);

        revoked.Should().Be(2);
        await RefreshFailsAsync(other1.RefreshToken.Token);
        await RefreshFailsAsync(other2.RefreshToken.Token);
        (await RefreshAsync(current.RefreshToken.Token)).SessionId.Should().Be(current.SessionId);
    }

    [Fact]
    public async Task Signing_in_beyond_the_session_limit_ends_the_least_recently_used_session()
    {
        var oldest = await SignInAsync();
        _host.Clock.Advance(TimeSpan.FromMinutes(1));
        var second = await SignInAsync();
        _host.Clock.Advance(TimeSpan.FromMinutes(1));
        var third = await SignInAsync();
        _host.Clock.Advance(TimeSpan.FromMinutes(1));

        var fourth = await SignInAsync(); // limit is 3 in this test

        (await LoadSessionAsync(oldest.SessionId)).RevokedReason.Should().Be(SessionRevocationReason.SessionLimitReached);
        var active = await Sessions.ListActiveAsync(oldest.User.Id, null, CancellationToken.None);
        active.Select(s => s.Id).Should().BeEquivalentTo([second.SessionId, third.SessionId, fourth.SessionId]);
    }

    [Fact]
    public async Task Long_user_agents_are_truncated()
    {
        var login = await SignInAsync(client: new ClientInfo(new string('x', 2000), "::1"));

        (await LoadSessionAsync(login.SessionId)).UserAgent.Should().HaveLength(UserSession.UserAgentMaxLength);
    }
}
