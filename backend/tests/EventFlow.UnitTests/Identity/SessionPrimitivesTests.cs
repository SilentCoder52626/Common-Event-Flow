using EventFlow.Api.Features.Auth;
using EventFlow.Infrastructure.Identity.Sessions;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.IdentityModel.Tokens;

namespace EventFlow.UnitTests.Identity;

public class SessionPrimitivesTests
{
    [Fact]
    public void Refresh_tokens_are_random_256_bit_url_safe_values()
    {
        var tokens = Enumerable.Range(0, 100).Select(_ => RefreshTokenGenerator.NewToken()).ToList();

        tokens.Should().OnlyHaveUniqueItems();
        tokens.Should().AllSatisfy(t =>
        {
            Base64UrlEncoder.DecodeBytes(t).Should().HaveCount(32);
            t.Should().MatchRegex("^[A-Za-z0-9_-]+$");
        });
    }

    [Fact]
    public void Hash_is_deterministic_sha256_hex()
    {
        var hash = RefreshTokenGenerator.Hash("abc");

        hash.Should().Be("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
        RefreshTokenGenerator.Hash("abc").Should().Be(hash);
        hash.Should().HaveLength(RefreshToken.TokenHashLength);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Refresh_cookie_is_http_only_strict_and_scoped_to_auth(bool secure)
    {
        var expires = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

        var options = RefreshTokenCookie.CreateOptions(expires, secure);

        options.HttpOnly.Should().BeTrue();
        options.SameSite.Should().Be(SameSiteMode.Strict);
        options.Path.Should().Be("/api/v1/auth");
        options.Secure.Should().Be(secure);
        options.Expires.Should().Be(expires);
    }

    [Fact]
    public void Refresh_cookie_round_trips_and_clears()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Cookie = $"{RefreshTokenCookie.Name}=abc123";

        RefreshTokenCookie.Read(context.Request).Should().Be("abc123");

        RefreshTokenCookie.Clear(context.Response, secure: true);
        var header = context.Response.Headers.SetCookie.ToString();
        header.Should().Contain($"{RefreshTokenCookie.Name}=;").And.Contain("path=/api/v1/auth")
            .And.Contain("httponly").And.Contain("samesite=strict");
    }

    [Fact]
    public void Missing_cookie_reads_as_null()
        => RefreshTokenCookie.Read(new DefaultHttpContext().Request).Should().BeNull();

    [Fact]
    public void Session_options_defaults_are_valid()
        => new UserSessionOptionsValidator().Validate(null, new UserSessionOptions()).Succeeded.Should().BeTrue();

    [Fact]
    public void Session_lifetime_shorter_than_token_lifetime_is_rejected()
    {
        var result = new UserSessionOptionsValidator().Validate(
            null, new UserSessionOptions { RefreshTokenLifetimeDays = 30, SessionMaxLifetimeDays = 7 });

        result.FailureMessage.Should().Contain("SessionMaxLifetimeDays");
    }

    [Fact]
    public void Revoking_twice_keeps_the_first_reason()
    {
        var session = new UserSession();
        var t1 = DateTimeOffset.UtcNow;

        session.Revoke(t1, SessionRevocationReason.RefreshTokenReuse);
        session.Revoke(t1.AddMinutes(1), SessionRevocationReason.SignedOut);

        session.RevokedReason.Should().Be(SessionRevocationReason.RefreshTokenReuse);
        session.RevokedAtUtc.Should().Be(t1);
    }
}
