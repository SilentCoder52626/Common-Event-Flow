using EventFlow.Application.Identity;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Identity;
using EventFlow.Infrastructure.Email;
using EventFlow.Infrastructure.Identity;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;

namespace EventFlow.UnitTests.Identity;

/// <summary>Email verification and password reset, following the links in captured emails.</summary>
public sealed class AccountRecoveryTests : IAsyncDisposable
{
    private const string Email = "asha@example.com";
    private const string NewPassword = "Pokhara-Lake-2027";

    private readonly IdentityTestHost _host = new();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private IIdentityService Identity => _host.Identity;

    private Task<UserSummary> RegisterUnconfirmedAsync() => _host.RegisterAsync(Email, confirmEmail: false);

    private static async Task<DomainException> FailsAsync(Func<Task> act) =>
        (await act.Should().ThrowAsync<DomainException>()).Which;

    private Task<DomainException> LoginFailsAsync(string password = IdentityTestHost.ValidPassword) =>
        FailsAsync(() => _host.LoginAsync(Email, password));

    private async Task<(Guid UserId, string Token)> RequestResetLinkAsync()
    {
        await Identity.RequestPasswordResetAsync(Email, CancellationToken.None);
        var email = _host.Email.LastTo(Email);
        email.Subject.Should().Be("Reset your password");
        return TestEmailSender.ParseLink(email);
    }

    // ---- Verification ------------------------------------------------------------------------

    [Fact]
    public async Task Registration_sends_a_verification_link_that_confirms_the_email()
    {
        var registered = await RegisterUnconfirmedAsync();

        var email = _host.Email.LastTo(Email);
        email.Subject.Should().Be("Confirm your email address");
        email.TextBody.Should().Contain("https://events.example.test/verify-email?userId=");
        var (userId, token) = TestEmailSender.ParseLink(email);
        userId.Should().Be(registered.Id);

        await Identity.ConfirmEmailAsync(userId, token, CancellationToken.None);

        (await _host.LoginAsync(Email)).User.EmailConfirmed.Should().BeTrue();
    }

    [Fact]
    public async Task Unconfirmed_accounts_cannot_sign_in_and_are_told_so_only_with_the_right_password()
    {
        await RegisterUnconfirmedAsync();

        (await LoginFailsAsync()).Code.Should().Be(ErrorCodes.EmailNotConfirmed);
        (await LoginFailsAsync("Wrong-password-1")).Code.Should().Be(ErrorCodes.InvalidCredentials);
    }

    [Fact]
    public async Task Wrong_passwords_on_unconfirmed_accounts_still_count_towards_lockout()
    {
        await RegisterUnconfirmedAsync();

        for (var attempt = 1; attempt < IdentityPolicy.MaxFailedSignInAttempts; attempt++)
        {
            (await LoginFailsAsync("Wrong-password-1")).Code.Should().Be(ErrorCodes.InvalidCredentials);
        }

        (await LoginFailsAsync("Wrong-password-1")).Code.Should().Be(ErrorCodes.AccountLocked);
        (await LoginFailsAsync()).Code.Should().Be(ErrorCodes.AccountLocked);
    }

    [Fact]
    public async Task Tampered_or_misdirected_verification_links_are_rejected()
    {
        var registered = await RegisterUnconfirmedAsync();
        var (userId, token) = TestEmailSender.ParseLink(_host.Email.LastTo(Email));
        var other = await _host.RegisterAsync("other@example.com", confirmEmail: false);

        (await FailsAsync(() => Identity.ConfirmEmailAsync(userId, token[..^4] + "AAAA", CancellationToken.None)))
            .Code.Should().Be(ErrorCodes.InvalidOrExpiredToken);
        (await FailsAsync(() => Identity.ConfirmEmailAsync(other.Id, token, CancellationToken.None)))
            .Code.Should().Be(ErrorCodes.InvalidOrExpiredToken);
        (await FailsAsync(() => Identity.ConfirmEmailAsync(Guid.NewGuid(), token, CancellationToken.None)))
            .Code.Should().Be(ErrorCodes.InvalidOrExpiredToken);
        (await FailsAsync(() => Identity.ConfirmEmailAsync(registered.Id, "%%not-base64%%", CancellationToken.None)))
            .Type.Should().Be(ErrorType.Validation);
    }

    [Fact]
    public async Task Clicking_the_verification_link_twice_is_harmless()
    {
        await RegisterUnconfirmedAsync();
        var (userId, token) = TestEmailSender.ParseLink(_host.Email.LastTo(Email));

        await Identity.ConfirmEmailAsync(userId, token, CancellationToken.None);
        var again = () => Identity.ConfirmEmailAsync(userId, token, CancellationToken.None);

        await again.Should().NotThrowAsync();
    }

    [Fact]
    public async Task A_password_reset_token_cannot_confirm_an_email()
    {
        var registered = await RegisterUnconfirmedAsync();
        await Identity.RequestPasswordResetAsync(Email, CancellationToken.None);
        var (_, resetToken) = TestEmailSender.ParseLink(_host.Email.LastTo(Email));

        (await FailsAsync(() => Identity.ConfirmEmailAsync(registered.Id, resetToken, CancellationToken.None)))
            .Code.Should().Be(ErrorCodes.InvalidOrExpiredToken);
    }

    [Fact]
    public async Task Resend_sends_only_to_existing_unconfirmed_accounts()
    {
        await RegisterUnconfirmedAsync();
        await _host.RegisterAsync("confirmed@example.com");
        _host.Email.Clear();
        _host.Clock.Advance(AccountEmailCooldown.Cooldown); // past the cooldown started by registration

        await Identity.ResendEmailConfirmationAsync(Email, CancellationToken.None);
        await Identity.ResendEmailConfirmationAsync("confirmed@example.com", CancellationToken.None);
        await Identity.ResendEmailConfirmationAsync("nobody@example.com", CancellationToken.None);

        _host.Email.Sent.Select(m => m.ToAddress).Should().Equal(Email);
    }

    [Fact]
    public async Task Registration_succeeds_even_if_the_email_cannot_be_sent()
    {
        _host.Email.Fail = true;

        var registered = await RegisterUnconfirmedAsync();

        registered.Email.Should().Be(Email);
        _host.Email.Fail = false;
        await Identity.ResendEmailConfirmationAsync(Email, CancellationToken.None);
        _host.Email.Sent.Should().ContainSingle();
    }

    // ---- Password reset ----------------------------------------------------------------------

    [Fact]
    public async Task Forgot_password_is_silent_for_unknown_and_inactive_accounts()
    {
        var suspended = await _host.RegisterAsync("suspended@example.com");
        var user = (await _host.Users.FindByIdAsync(suspended.Id.ToString()))!;
        user.Status = UserStatus.Suspended;
        await _host.Users.UpdateAsync(user);
        _host.Email.Clear();

        await Identity.RequestPasswordResetAsync("nobody@example.com", CancellationToken.None);
        await Identity.RequestPasswordResetAsync("suspended@example.com", CancellationToken.None);

        _host.Email.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task Reset_sets_the_new_password_and_signs_out_every_session()
    {
        await _host.RegisterAsync(Email);
        var laptop = await _host.LoginAsync(Email);
        var phone = await _host.LoginAsync(Email);
        var (userId, token) = await RequestResetLinkAsync();

        await Identity.ResetPasswordAsync(userId, token, NewPassword, CancellationToken.None);

        (await LoginFailsAsync()).Code.Should().Be(ErrorCodes.InvalidCredentials);
        (await _host.LoginAsync(Email, NewPassword)).User.Id.Should().Be(userId);
        foreach (var old in new[] { laptop, phone })
        {
            (await FailsAsync(() => _host.Sessions.RefreshAsync(old.RefreshToken.Token, ClientInfo.Unknown, CancellationToken.None)))
                .Code.Should().Be(ErrorCodes.InvalidRefreshToken);
        }
        _host.Email.LastTo(Email).Subject.Should().Be("Your password was changed");
    }

    [Fact]
    public async Task A_reset_link_works_only_once_and_older_links_die_with_it()
    {
        await _host.RegisterAsync(Email);
        var (userId, older) = await RequestResetLinkAsync();
        _host.Clock.Advance(AccountEmailCooldown.Cooldown);
        var (_, newer) = await RequestResetLinkAsync();
        newer.Should().NotBe(older);

        await Identity.ResetPasswordAsync(userId, newer, NewPassword, CancellationToken.None);

        (await FailsAsync(() => Identity.ResetPasswordAsync(userId, newer, "Another-Pass-99", CancellationToken.None)))
            .Code.Should().Be(ErrorCodes.InvalidOrExpiredToken);
        (await FailsAsync(() => Identity.ResetPasswordAsync(userId, older, "Another-Pass-99", CancellationToken.None)))
            .Code.Should().Be(ErrorCodes.InvalidOrExpiredToken);
    }

    [Fact]
    public async Task Reset_clears_lockout_and_confirms_the_email()
    {
        await RegisterUnconfirmedAsync();
        for (var attempt = 0; attempt < IdentityPolicy.MaxFailedSignInAttempts; attempt++)
        {
            await LoginFailsAsync("Wrong-password-1");
        }
        (await LoginFailsAsync()).Code.Should().Be(ErrorCodes.AccountLocked);
        var (userId, token) = await RequestResetLinkAsync();

        await Identity.ResetPasswordAsync(userId, token, NewPassword, CancellationToken.None);

        var login = await _host.LoginAsync(Email, NewPassword);
        login.User.EmailConfirmed.Should().BeTrue();
    }

    [Fact]
    public async Task Weak_new_passwords_are_reported_on_the_new_password_field()
    {
        await _host.RegisterAsync(Email);
        var (userId, token) = await RequestResetLinkAsync();

        var error = await FailsAsync(() => Identity.ResetPasswordAsync(userId, token, "weak", CancellationToken.None));

        error.Code.Should().Be(ErrorCodes.ValidationFailed);
        error.Errors.Should().ContainKey("newPassword").WhoseValue.Should().NotBeEmpty();
        (await _host.LoginAsync(Email)).Should().NotBeNull("the old password still works after a rejected reset");
    }

    [Fact]
    public async Task An_email_confirmation_token_cannot_reset_a_password()
    {
        var registered = await RegisterUnconfirmedAsync();
        var (_, confirmToken) = TestEmailSender.ParseLink(_host.Email.LastTo(Email));

        (await FailsAsync(() => Identity.ResetPasswordAsync(registered.Id, confirmToken, NewPassword, CancellationToken.None)))
            .Code.Should().Be(ErrorCodes.InvalidOrExpiredToken);
    }

    // ---- Email cooldown ----------------------------------------------------------------------

    [Fact]
    public async Task Repeated_reset_requests_send_one_email_per_cooldown()
    {
        await _host.RegisterAsync(Email);
        _host.Email.Clear();

        for (var i = 0; i < 5; i++)
        {
            await Identity.RequestPasswordResetAsync(Email, CancellationToken.None);
        }
        _host.Email.Sent.Should().ContainSingle("the inbox must not be flooded");

        _host.Clock.Advance(AccountEmailCooldown.Cooldown);
        await Identity.RequestPasswordResetAsync(Email, CancellationToken.None);
        _host.Email.Sent.Should().HaveCount(2);
    }

    [Fact]
    public async Task Resend_right_after_registration_waits_for_the_cooldown()
    {
        await RegisterUnconfirmedAsync();

        await Identity.ResendEmailConfirmationAsync(Email, CancellationToken.None);
        _host.Email.Sent.Should().ContainSingle();

        _host.Clock.Advance(AccountEmailCooldown.Cooldown - TimeSpan.FromSeconds(1));
        await Identity.ResendEmailConfirmationAsync(Email, CancellationToken.None);
        _host.Email.Sent.Should().ContainSingle();

        _host.Clock.Advance(TimeSpan.FromSeconds(1));
        await Identity.ResendEmailConfirmationAsync(Email, CancellationToken.None);
        _host.Email.Sent.Should().HaveCount(2);
    }

    [Fact]
    public async Task Verification_and_reset_emails_have_separate_cooldowns()
    {
        await RegisterUnconfirmedAsync(); // verification email (starts its cooldown)

        await Identity.RequestPasswordResetAsync(Email, CancellationToken.None);

        _host.Email.Sent.Select(m => m.Subject).Should().Equal("Confirm your email address", "Reset your password");
    }

    [Fact]
    public async Task Cooldowns_are_per_account()
    {
        await _host.RegisterAsync(Email);
        await _host.RegisterAsync("other@example.com");
        _host.Email.Clear();

        await Identity.RequestPasswordResetAsync(Email, CancellationToken.None);
        await Identity.RequestPasswordResetAsync("other@example.com", CancellationToken.None);

        _host.Email.Sent.Should().HaveCount(2);
    }

    [Fact]
    public async Task A_failed_send_does_not_start_the_cooldown()
    {
        await _host.RegisterAsync(Email);
        _host.Email.Clear();
        _host.Email.Fail = true;
        await Identity.RequestPasswordResetAsync(Email, CancellationToken.None);

        _host.Email.Fail = false;
        await Identity.RequestPasswordResetAsync(Email, CancellationToken.None);

        _host.Email.Sent.Should().ContainSingle("the user can retry immediately after a delivery failure");
    }
}
