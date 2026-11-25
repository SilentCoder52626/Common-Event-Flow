using EventFlow.Api.Features.Organizers;
using EventFlow.Application.Organizers;
using FluentAssertions;

namespace EventFlow.UnitTests.Organizers;

/// <summary>
/// The public organizer view must contain only published fields (FR-ORG-03). Adding a property
/// to these types should be a deliberate decision, so this test lists them exactly.
/// </summary>
public class OrganizerContractTests
{
    private static readonly string[] PublicFields =
    [
        "Id", "DisplayName", "Description", "LogoUrl", "PublicEmail", "PublicPhone", "WebsiteUrl", "SocialLinks", "MemberSince",
    ];

    private static IEnumerable<string> PropertiesOf(Type type) => type.GetProperties().Select(p => p.Name);

    [Theory]
    [InlineData(typeof(PublicOrganizerResponse))]
    [InlineData(typeof(PublicOrganizerProfile))]
    public void Public_views_expose_exactly_the_published_fields(Type type)
        => PropertiesOf(type).Should().BeEquivalentTo(PublicFields);

    [Theory]
    [InlineData(typeof(PublicOrganizerResponse))]
    [InlineData(typeof(PublicOrganizerProfile))]
    [InlineData(typeof(OwnOrganizerResponse))]
    public void No_organizer_view_exposes_account_or_audit_fields(Type type)
        => PropertiesOf(type).Should().NotContain(
            ["UserId", "Email", "PhoneNumber", "CreatedByUserId", "UpdatedByUserId", "PasswordHash", "Status"]);

    [Fact]
    public void The_owner_view_adds_only_the_last_update_time()
        => PropertiesOf(typeof(OwnOrganizerResponse)).Except(PublicFields).Should().Equal("UpdatedAtUtc");

    [Fact]
    public void Public_category_view_exposes_only_display_fields()
        => PropertiesOf(typeof(EventFlow.Api.Features.Catalog.CategoryResponse))
            .Should().BeEquivalentTo("Id", "Name", "Slug", "Description");

    [Fact]
    public void Organizer_event_responses_do_not_expose_the_owner_account()
        => PropertiesOf(typeof(EventFlow.Api.Features.Events.OrganizerEventResponse))
            .Should().NotContain(["OrganizerUserId", "CreatedByUserId", "UpdatedByUserId", "RowVersion"]);
}
