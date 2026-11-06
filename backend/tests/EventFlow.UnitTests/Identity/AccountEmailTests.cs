using EventFlow.Infrastructure.Email;
using EventFlow.Infrastructure.Identity;
using FluentAssertions;
using Microsoft.Extensions.Options;

namespace EventFlow.UnitTests.Identity;

public class AccountEmailTests
{
    private static AccountLinks Links(string baseUrl = "https://events.example.test/") =>
        new(Options.Create(new AppUrlOptions { WebBaseUrl = baseUrl }));

    [Fact]
    public void Links_point_to_the_web_app_with_url_safe_tokens()
    {
        var userId = Guid.NewGuid();
        var link = Links().VerifyEmail(userId, "a+b/c==");

        link.Should().StartWith($"https://events.example.test/verify-email?userId={userId}&token=");
        link.Should().NotContain("+").And.NotContain("/c").And.NotContain("==");
    }

    [Fact]
    public void Tokens_round_trip_and_garbage_decodes_to_null()
    {
        var encoded = AccountLinks.EncodeToken("CfDJ8+abc/def==");

        AccountLinks.DecodeToken(encoded).Should().Be("CfDJ8+abc/def==");
        AccountLinks.DecodeToken("%%%").Should().BeNull();
        AccountLinks.DecodeToken("").Should().BeNull();
    }

    [Fact]
    public void User_supplied_names_cannot_inject_html()
    {
        var message = AccountEmails.VerifyEmail(
            "x@example.com", "<a href=\"https://evil.test\">Click</a>", "https://events.example.test/verify", TimeSpan.FromHours(24));

        message.HtmlBody.Should().NotContain("<a href=\"https://evil.test\"")
            .And.Contain("&lt;a href=&quot;https://evil.test&quot;&gt;");
    }

    [Fact]
    public void Emails_include_the_link_in_both_bodies_and_state_the_expiry()
    {
        var message = AccountEmails.ResetPassword(
            "x@example.com", "Asha", "https://events.example.test/reset?x=1", IdentityPolicy.PasswordResetTokenLifetime);

        message.TextBody.Should().Contain("https://events.example.test/reset?x=1").And.Contain("1 hour");
        message.HtmlBody.Should().Contain("https://events.example.test/reset?x=1");
        message.Subject.Should().Be("Reset your password");
    }

    [Theory]
    [InlineData("https://events.example.test", true)]
    [InlineData("http://localhost:5173", true)]
    [InlineData("", false)]
    [InlineData("/relative", false)]
    [InlineData("ftp://files.example.test", false)]
    public void Web_base_url_must_be_absolute_http(string url, bool valid)
        => new AppUrlOptionsValidator().Validate(null, new AppUrlOptions { WebBaseUrl = url }).Succeeded.Should().Be(valid);

    [Fact]
    public void Smtp_settings_are_validated()
    {
        var validator = new SmtpOptionsValidator();

        validator.Validate(null, new SmtpOptions { Host = "localhost", Port = 1025, FromAddress = "no-reply@example.test" })
            .Succeeded.Should().BeTrue();
        validator.Validate(null, new SmtpOptions { Host = "", FromAddress = "not-an-email" })
            .Failures.Should().HaveCount(2);
        validator.Validate(null, new SmtpOptions { Host = "smtp", FromAddress = "a@b.test", Username = "user" })
            .FailureMessage.Should().Contain("Password");
    }
}
