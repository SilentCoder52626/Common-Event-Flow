using EventFlow.Infrastructure.Identity;
using EventFlow.Infrastructure.Identity.Tokens;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace EventFlow.UnitTests.Identity;

public class AccessTokenServiceTests
{
    private readonly TestClock _clock = new(DateTimeOffset.UtcNow);
    private readonly JwtOptions _options = TestJwt.Options();
    private readonly ApplicationUser _user = new() { Email = "asha@example.com", Name = "Asha Rai" };
    private readonly Guid _sessionId = Guid.NewGuid();

    private AccessTokenService CreateService(JwtOptions? options = null) =>
        new(Microsoft.Extensions.Options.Options.Create(options ?? _options), _clock);

    private static async Task<TokenValidationResult> ValidateAsync(string token, JwtOptions options) =>
        await new JsonWebTokenHandler().ValidateTokenAsync(token, options.CreateValidationParameters());

    [Fact]
    public async Task Token_carries_identity_claims_and_validates()
    {
        var token = CreateService().Create(_user, ["Admin"], _sessionId);

        var result = await ValidateAsync(token.Token, _options);

        result.IsValid.Should().BeTrue();
        var jwt = (JsonWebToken)result.SecurityToken;
        jwt.Subject.Should().Be(_user.Id.ToString());
        jwt.GetClaim(JwtClaims.Email).Value.Should().Be("asha@example.com");
        jwt.GetClaim(JwtClaims.Name).Value.Should().Be("Asha Rai");
        jwt.Claims.Where(c => c.Type == JwtClaims.Role).Select(c => c.Value).Should().Equal("Admin");
        jwt.Id.Should().NotBeNullOrEmpty();
        jwt.GetClaim(JwtClaims.SessionId).Value.Should().Be(_sessionId.ToString());
        jwt.Issuer.Should().Be(_options.Issuer);
        jwt.Audiences.Should().Equal(_options.Audience);
    }

    [Fact]
    public void Expiry_follows_configured_lifetime()
    {
        var token = CreateService().Create(_user, [], _sessionId);

        token.ExpiresAtUtc.Should().Be(_clock.Now.AddMinutes(_options.AccessTokenLifetimeMinutes));
        new JsonWebToken(token.Token).ValidTo.Should().BeCloseTo(token.ExpiresAtUtc.UtcDateTime, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void Each_token_has_a_unique_id()
    {
        var service = CreateService();

        new JsonWebToken(service.Create(_user, [], _sessionId).Token).Id
            .Should().NotBe(new JsonWebToken(service.Create(_user, [], _sessionId).Token).Id);
    }

    [Fact]
    public void Token_contains_no_security_sensitive_user_fields()
    {
        _user.PasswordHash = "hash-value";
        _user.SecurityStamp = "stamp-value";

        var payload = Base64UrlEncoder.Decode(CreateService().Create(_user, [], _sessionId).Token.Split('.')[1]);

        payload.Should().NotContain("hash-value").And.NotContain("stamp-value");
    }

    [Fact]
    public async Task Expired_token_is_rejected()
    {
        _clock.Now = DateTimeOffset.UtcNow.AddHours(-2);
        var token = CreateService().Create(_user, [], _sessionId);

        (await ValidateAsync(token.Token, _options)).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Token_signed_with_another_key_is_rejected()
    {
        var otherKey = TestJwt.Options(o => o.SigningKey = Convert.ToBase64String(new byte[48]));
        var forged = CreateService(otherKey).Create(_user, ["Admin"], _sessionId);

        (await ValidateAsync(forged.Token, _options)).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Token_for_another_audience_or_issuer_is_rejected()
    {
        var wrongAudience = CreateService(TestJwt.Options(o => o.Audience = "other-app")).Create(_user, [], _sessionId);
        var wrongIssuer = CreateService(TestJwt.Options(o => o.Issuer = "someone-else")).Create(_user, [], _sessionId);

        (await ValidateAsync(wrongAudience.Token, _options)).IsValid.Should().BeFalse();
        (await ValidateAsync(wrongIssuer.Token, _options)).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Tampered_payload_is_rejected()
    {
        var parts = CreateService().Create(_user, [], _sessionId).Token.Split('.');
        var payload = Base64UrlEncoder.Decode(parts[1]).Replace("\"name\":\"Asha Rai\"", "\"name\":\"Mallory\"");
        var tampered = $"{parts[0]}.{Base64UrlEncoder.Encode(payload)}.{parts[2]}";

        (await ValidateAsync(tampered, _options)).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Unsigned_token_is_rejected()
    {
        var unsigned = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            Expires = DateTime.UtcNow.AddMinutes(5),
            Claims = new Dictionary<string, object> { [JwtClaims.Role] = "Admin" },
        });

        (await ValidateAsync(unsigned, _options)).IsValid.Should().BeFalse();
    }
}
