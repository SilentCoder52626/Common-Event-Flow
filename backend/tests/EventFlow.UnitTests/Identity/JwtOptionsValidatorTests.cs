using EventFlow.Infrastructure.Identity.Tokens;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;

namespace EventFlow.UnitTests.Identity;

public class JwtOptionsValidatorTests
{
    private readonly JwtOptionsValidator _validator = new();

    [Fact]
    public void Valid_options_pass()
        => _validator.Validate(null, TestJwt.Options()).Succeeded.Should().BeTrue();

    [Theory]
    [InlineData("")]
    [InlineData("CHANGE_ME_base64_random_32_bytes_or_more")]
    public void Missing_or_placeholder_signing_key_fails(string key)
    {
        var result = _validator.Validate(null, TestJwt.Options(o => o.SigningKey = key));

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("Jwt:SigningKey is not set");
    }

    [Fact]
    public void Non_base64_signing_key_fails()
        => _validator.Validate(null, TestJwt.Options(o => o.SigningKey = "not base64 !!"))
            .FailureMessage.Should().Contain("base64");

    [Fact]
    public void Signing_key_shorter_than_256_bits_fails()
    {
        var shortKey = Convert.ToBase64String(new byte[16]);

        _validator.Validate(null, TestJwt.Options(o => o.SigningKey = shortKey))
            .FailureMessage.Should().Contain("at least 32 bytes");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(61)]
    public void Access_token_lifetime_out_of_range_fails(int minutes)
        => _validator.Validate(null, TestJwt.Options(o => o.AccessTokenLifetimeMinutes = minutes))
            .Failed.Should().BeTrue();

    [Fact]
    public void Missing_issuer_and_audience_fail()
    {
        var result = _validator.Validate(null, TestJwt.Options(o =>
        {
            o.Issuer = " ";
            o.Audience = "";
        }));

        result.Failures.Should().Contain(f => f.Contains("Issuer")).And.Contain(f => f.Contains("Audience"));
    }
}
