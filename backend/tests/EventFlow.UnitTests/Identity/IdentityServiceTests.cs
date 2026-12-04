using EventFlow.Application.Identity;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Identity;
using EventFlow.Infrastructure.Identity;
using EventFlow.Infrastructure.Identity.Tokens;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.JsonWebTokens;

namespace EventFlow.UnitTests.Identity;

/// <summary>
/// Runs the real ASP.NET Identity stack (UserManager, SignInManager, hasher, lockout) with the
/// production policy over an in-memory database.
/// </summary>
public sealed class IdentityServiceTests : IAsyncDisposable
{
    private const string ValidPassword = IdentityTestHost.ValidPassword;

    private readonly IdentityTestHost _host = new();

    private IIdentityService Service => _host.Identity;

    private UserManager<ApplicationUser> Users => _host.Users;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private Task<UserSummary> RegisterAsync(string email = "asha@example.com", string password = ValidPassword) =>
        _host.RegisterAsync(email, password);

    private Task<LoginResult> LoginAsync(string email = "asha@example.com", string password = ValidPassword) =>
        _host.LoginAsync(email, password);

    private async Task<DomainException> LoginFailsAsync(string email = "asha@example.com", string password = ValidPassword)
    {
        var act = () => LoginAsync(email, password);
        return (await act.Should().ThrowAsync<DomainException>()).Which;
    }

    // ---- Registration ----------------------------------------------------------------------

    [Fact]
    public async Task Register_creates_an_active_user_with_a_hashed_password()
    {
        var summary = await RegisterAsync(" Asha@Example.com ");

        summary.Email.Should().Be("Asha@Example.com");
        summary.Name.Should().Be("Asha Rai");
        summary.EmailConfirmed.Should().BeFalse();
        summary.Roles.Should().Equal(PlatformRoles.User);

        var user = await Users.FindByIdAsync(summary.Id.ToString());
        user!.Status.Should().Be(UserStatus.Active);
        user.UserName.Should().Be("Asha@Example.com");
        user.PasswordHash.Should().NotBeNullOrEmpty().And.NotContain(ValidPassword);
    }

    [Fact]
    public async Task Everyone_who_signs_up_is_a_regular_user()
    {
        await _host.SeedAsync();
        var summary = await RegisterAsync();

        (await Users.GetRolesAsync((await Users.FindByIdAsync(summary.Id.ToString()))!)).Should().Equal(PlatformRoles.User);
        (await LoginAsync()).User.Roles.Should().Equal(PlatformRoles.User);
    }

    [Fact]
    public async Task Sign_up_still_works_where_the_role_is_missing_and_the_seeder_fixes_it_later()
    {
        // No SeedAsync: the roles are not in this database, as on one that is not migrated.
        var summary = await RegisterAsync();

        (await Users.FindByIdAsync(summary.Id.ToString())).Should().NotBeNull();
    }

    [Fact]
    public async Task Register_rejects_an_email_that_differs_only_by_case()
    {
        await RegisterAsync("asha@example.com");

        var act = () => RegisterAsync("ASHA@example.COM");

        var error = (await act.Should().ThrowAsync<DomainException>()).Which;
        error.Code.Should().Be(ErrorCodes.EmailAlreadyRegistered);
        error.Type.Should().Be(ErrorType.Conflict);
    }

    [Theory]
    [InlineData("Short1A")]           // too short
    [InlineData("alllowercase123")]   // no upper case
    [InlineData("ALLUPPERCASE123")]   // no lower case
    [InlineData("NoDigitsAtAllHere")] // no digit
    [InlineData("Aa1Aa1Aa1Aa1")]      // too few unique characters
    public async Task Register_enforces_the_password_policy_with_field_errors(string password)
    {
        var act = () => RegisterAsync(password: password);

        var error = (await act.Should().ThrowAsync<DomainException>()).Which;
        error.Code.Should().Be(ErrorCodes.ValidationFailed);
        error.Type.Should().Be(ErrorType.Validation);
        error.Errors.Should().ContainKey(IdentityErrorMapper.PasswordField)
            .WhoseValue.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Register_accepts_emails_with_plus_and_apostrophe()
    {
        var summary = await RegisterAsync("o'brien+events@example.com");

        summary.Email.Should().Be("o'brien+events@example.com");
    }

    // ---- Sign-in -----------------------------------------------------------------------------

    [Fact]
    public async Task Login_returns_a_token_for_the_user_with_their_roles()
    {
        var registered = await RegisterAsync();
        var roles = _host.Get<RoleManager<ApplicationRole>>();
        await roles.CreateAsync(new ApplicationRole("Admin"));
        await Users.AddToRoleAsync((await Users.FindByIdAsync(registered.Id.ToString()))!, "Admin");

        var result = await LoginAsync("ASHA@EXAMPLE.COM");

        result.User.Id.Should().Be(registered.Id);
        result.User.Roles.Should().Equal("Admin");
        var jwt = new JsonWebToken(result.AccessToken.Token);
        jwt.Subject.Should().Be(registered.Id.ToString());
        jwt.Claims.Where(c => c.Type == JwtClaims.Role).Select(c => c.Value).Should().Equal("Admin");
    }

    [Fact]
    public async Task Wrong_password_and_unknown_email_fail_identically()
    {
        await RegisterAsync();

        var wrongPassword = await LoginFailsAsync(password: "Wrong-password-1");
        var unknownEmail = await LoginFailsAsync(email: "nobody@example.com");

        wrongPassword.Code.Should().Be(ErrorCodes.InvalidCredentials);
        wrongPassword.Type.Should().Be(ErrorType.Unauthorized);
        unknownEmail.Code.Should().Be(wrongPassword.Code);
        unknownEmail.Message.Should().Be(wrongPassword.Message);
    }

    [Fact]
    public async Task Account_locks_after_repeated_failures_and_then_refuses_the_right_password()
    {
        await RegisterAsync();

        for (var attempt = 1; attempt < IdentityPolicy.MaxFailedSignInAttempts; attempt++)
        {
            (await LoginFailsAsync(password: "Wrong-password-1")).Code.Should().Be(ErrorCodes.InvalidCredentials);
        }

        (await LoginFailsAsync(password: "Wrong-password-1")).Code.Should().Be(ErrorCodes.AccountLocked);
        (await LoginFailsAsync()).Code.Should().Be(ErrorCodes.AccountLocked);
    }

    [Fact]
    public async Task Successful_login_resets_the_failure_count()
    {
        await RegisterAsync();
        for (var attempt = 1; attempt < IdentityPolicy.MaxFailedSignInAttempts; attempt++)
        {
            await LoginFailsAsync(password: "Wrong-password-1");
        }

        await LoginAsync();

        (await LoginFailsAsync(password: "Wrong-password-1")).Code.Should().Be(ErrorCodes.InvalidCredentials);
    }

    [Theory]
    [InlineData(UserStatus.Suspended, ErrorCodes.AccountSuspended)]
    [InlineData(UserStatus.Deactivated, ErrorCodes.AccountDeactivated)]
    public async Task Inactive_accounts_cannot_sign_in(UserStatus status, string expectedCode)
    {
        var registered = await RegisterAsync();
        var user = (await Users.FindByIdAsync(registered.Id.ToString()))!;
        user.Status = status;
        await Users.UpdateAsync(user);

        var error = await LoginFailsAsync();

        error.Code.Should().Be(expectedCode);
        error.Type.Should().Be(ErrorType.Forbidden);
    }

    [Fact]
    public async Task Account_status_is_not_revealed_without_the_right_password()
    {
        var registered = await RegisterAsync();
        var user = (await Users.FindByIdAsync(registered.Id.ToString()))!;
        user.Status = UserStatus.Suspended;
        await Users.UpdateAsync(user);

        (await LoginFailsAsync(password: "Wrong-password-1")).Code.Should().Be(ErrorCodes.InvalidCredentials);
    }
}
