using EventFlow.Domain.Common;
using FluentAssertions;

namespace EventFlow.UnitTests.Catalog;

public class SlugTests
{
    [Theory]
    [InlineData("Arts & Culture", "arts-culture")]
    [InlineData("  Music   &   Performance  ", "music-performance")]
    [InlineData("Café Crème Fête", "cafe-creme-fete")]
    [InlineData("Tech Talks 2026!", "tech-talks-2026")]
    [InlineData("---Already--Hyphenated---", "already-hyphenated")]
    [InlineData("C# & .NET Meetup", "c-net-meetup")]
    public void Text_becomes_a_clean_url_slug(string text, string expected)
        => Slug.From(text, 70).Should().Be(expected);

    [Theory]
    [InlineData("संगीत कार्यक्रम")] // Devanagari only
    [InlineData("!!!")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Text_without_latin_letters_or_digits_gives_an_empty_slug(string? text)
        => Slug.From(text, 70).Should().BeEmpty();

    [Fact]
    public void Long_text_is_cut_at_the_limit_without_a_trailing_hyphen()
    {
        var slug = Slug.From("alpha beta gamma delta", 11); // "alpha-beta-" before trimming

        slug.Should().Be("alpha-beta");
        Slug.IsValid(slug, 11).Should().BeTrue();
    }

    [Theory]
    [InlineData("technology", true)]
    [InlineData("music-2026", true)]
    [InlineData("Music", false)]
    [InlineData("music--live", false)]
    [InlineData("-music", false)]
    [InlineData("music-", false)]
    [InlineData("music live", false)]
    [InlineData("संगीत", false)]
    [InlineData("", false)]
    public void Validity_follows_the_lowercase_hyphenated_format(string slug, bool valid)
        => Slug.IsValid(slug, 70).Should().Be(valid);
}
