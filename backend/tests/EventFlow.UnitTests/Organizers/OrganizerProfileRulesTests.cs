using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Organizers;
using FluentAssertions;

namespace EventFlow.UnitTests.Organizers;

public class OrganizerProfileRulesTests
{
    private static OrganizerProfileDetails Valid(
        string? displayName = "Kathmandu Tech Meetups",
        string? description = null,
        string? logoUrl = null,
        string? publicEmail = null,
        string? publicPhone = null,
        string? websiteUrl = null,
        IReadOnlyList<SocialLinkDetails>? socialLinks = null) =>
        new(displayName, description, logoUrl, publicEmail, publicPhone, websiteUrl, socialLinks);

    private static Dictionary<string, string[]> ErrorsOf(OrganizerProfileDetails details)
    {
        var act = () => OrganizerProfileRules.Normalize(details);
        var error = act.Should().Throw<DomainException>().Which;
        error.Code.Should().Be(ErrorCodes.ValidationFailed);
        return error.Errors.ToDictionary(e => e.Key, e => e.Value);
    }

    [Fact]
    public void Values_are_trimmed_and_blanks_become_null()
    {
        var result = OrganizerProfileRules.Normalize(Valid(
            displayName: "  KTM Meetups  ",
            description: "   ",
            publicEmail: " hello@ktm.example.com ",
            websiteUrl: ""));

        result.DisplayName.Should().Be("KTM Meetups");
        result.Description.Should().BeNull();
        result.PublicEmail.Should().Be("hello@ktm.example.com");
        result.WebsiteUrl.Should().BeNull();
        result.SocialLinks.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("A")]
    public void Display_name_is_required_and_meaningful(string? name)
        => ErrorsOf(Valid(displayName: name)).Should().ContainKey("displayName");

    [Fact]
    public void Overlong_display_name_and_description_are_rejected()
    {
        var errors = ErrorsOf(Valid(displayName: new string('n', 101), description: new string('d', 2001)));

        errors.Keys.Should().BeEquivalentTo("displayName", "description");
    }

    [Theory]
    [InlineData("javascript:alert(document.cookie)")]
    [InlineData("JAVASCRIPT:alert(1)")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    [InlineData("vbscript:msgbox(1)")]
    [InlineData("ftp://files.example.com")]
    [InlineData("//evil.example.com")]
    [InlineData("/relative/path")]
    [InlineData("www.example.com")]
    [InlineData("https://user:password@example.com")]
    public void Website_links_that_are_not_plain_http_are_refused(string url)
        => ErrorsOf(Valid(websiteUrl: url)).Should().ContainKey("websiteUrl");

    [Theory]
    [InlineData("https://ktm.example.com")]
    [InlineData("http://ktm.example.com/about?x=1")]
    public void Http_and_https_websites_are_accepted(string url)
        => OrganizerProfileRules.Normalize(Valid(websiteUrl: url)).WebsiteUrl.Should().Be(url);

    [Fact]
    public void Logo_must_use_https()
    {
        ErrorsOf(Valid(logoUrl: "http://cdn.example.com/logo.png")).Should().ContainKey("logoUrl");
        OrganizerProfileRules.Normalize(Valid(logoUrl: "https://cdn.example.com/logo.png")).LogoUrl
            .Should().Be("https://cdn.example.com/logo.png");
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("hello@localhost")]
    [InlineData("Hello <hello@ktm.example.com>")]
    public void Public_email_must_be_a_plain_address(string email)
        => ErrorsOf(Valid(publicEmail: email)).Should().ContainKey("publicEmail");

    [Fact]
    public void Public_phone_is_validated()
    {
        ErrorsOf(Valid(publicPhone: "call us")).Should().ContainKey("publicPhone");
        OrganizerProfileRules.Normalize(Valid(publicPhone: "+977 1-4412345")).PublicPhone.Should().Be("+977 1-4412345");
    }

    [Fact]
    public void Social_links_are_validated_individually_with_indexed_fields()
    {
        var errors = ErrorsOf(Valid(socialLinks:
        [
            new(SocialPlatform.Facebook, "https://facebook.com/ktm"),
            new(SocialPlatform.Instagram, "javascript:alert(1)"),
            new(SocialPlatform.Facebook, "https://facebook.com/other"),
            new((SocialPlatform)99, "https://example.com"),
        ]));

        errors.Keys.Should().BeEquivalentTo("socialLinks[1].url", "socialLinks[2].platform", "socialLinks[3].platform");
    }

    [Fact]
    public void Several_other_links_are_allowed_but_at_most_six_links_in_total()
    {
        var two = OrganizerProfileRules.Normalize(Valid(socialLinks:
        [
            new(SocialPlatform.Other, "https://a.example.com"),
            new(SocialPlatform.Other, "https://b.example.com"),
        ]));
        two.SocialLinks.Should().HaveCount(2);

        var seven = Enumerable.Range(0, 7).Select(i => new SocialLinkDetails(SocialPlatform.Other, $"https://{i}.example.com")).ToList();
        ErrorsOf(Valid(socialLinks: seven)).Should().ContainKey("socialLinks");
    }

    [Fact]
    public void All_problems_are_reported_together()
        => ErrorsOf(Valid(displayName: "", websiteUrl: "javascript:x", publicEmail: "nope"))
            .Keys.Should().BeEquivalentTo("displayName", "websiteUrl", "publicEmail");

    [Fact]
    public void A_profile_must_belong_to_a_user()
    {
        var act = () => OrganizerProfile.Create(Guid.Empty, Valid());
        act.Should().Throw<ArgumentException>();
    }
}
