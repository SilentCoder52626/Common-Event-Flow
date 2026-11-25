using System.Text.Json;
using EventFlow.Application.Common;
using EventFlow.Domain.Catalog;
using EventFlow.Infrastructure.Audit;
using FluentAssertions;

namespace EventFlow.UnitTests.Audit;

public class AuditPrimitivesTests
{
    [Fact]
    public void Sensitive_fields_are_stripped_at_every_level()
    {
        var json = AuditJson.Serialize(new
        {
            title = "Meetup",
            password = "hunter2",
            refresh_token = "abc",
            nested = new { JoinUrl = "https://zoom.us/j/1", joinInstructions = "Passcode 1", city = "Kathmandu" },
            items = new[] { new { apiSecret = "s", name = "ok" } },
            passwordHash = "x",
        })!;

        json.Should().NotContain("hunter2").And.NotContain("abc").And.NotContain("zoom.us")
            .And.NotContain("Passcode").And.NotContain("apiSecret").And.NotContain("passwordHash");
        var doc = JsonDocument.Parse(json).RootElement;
        doc.GetProperty("title").GetString().Should().Be("Meetup");
        doc.GetProperty("nested").GetProperty("city").GetString().Should().Be("Kathmandu");
        doc.GetProperty("items")[0].GetProperty("name").GetString().Should().Be("ok");
    }

    [Theory]
    [InlineData("Password", true)]
    [InlineData("access_token", true)]
    [InlineData("SecurityStamp", true)]
    [InlineData("joinUrl", true)]
    [InlineData("TokenHash", true)]
    [InlineData("title", false)]
    [InlineData("joinLinkFingerprint", false)]
    public void Sensitive_names_are_recognised_regardless_of_style(string name, bool sensitive)
        => AuditJson.IsSensitive(name).Should().Be(sensitive);

    [Fact]
    public void Enums_are_written_as_names_and_null_stays_null()
    {
        AuditJson.Serialize(new { status = EventStatus.Published }).Should().Be("{\"status\":\"Published\"}");
        AuditJson.Serialize(null).Should().BeNull();
    }

    [Fact]
    public void Non_ascii_text_stays_readable()
        => AuditJson.Serialize(new { title = "काठमाडौं भेला" }).Should().Contain("काठमाडौं भेला");

    [Fact]
    public void Diff_keeps_only_changed_keys()
    {
        var (before, after) = AuditDiff.Changes(
            new Dictionary<string, object?> { ["title"] = "A", ["capacity"] = 100, ["summary"] = null },
            new Dictionary<string, object?> { ["title"] = "B", ["capacity"] = 100, ["summary"] = "New" });

        before.Should().BeEquivalentTo(new Dictionary<string, object?> { ["title"] = "A", ["summary"] = null });
        after.Should().BeEquivalentTo(new Dictionary<string, object?> { ["title"] = "B", ["summary"] = "New" });
    }

    [Fact]
    public void Diff_of_identical_snapshots_is_empty()
    {
        var snapshot = new Dictionary<string, object?> { ["title"] = "A", ["capacity"] = 100 };

        AuditDiff.Changes(snapshot, new Dictionary<string, object?>(snapshot)).After.Should().BeNull();
    }
}
