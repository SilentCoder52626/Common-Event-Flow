using EventFlow.Application.Organizers;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Identity;
using EventFlow.Domain.Organizers;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;

namespace EventFlow.UnitTests.Organizers;

public sealed class OrganizerProfileServiceTests : IAsyncDisposable
{
    private readonly IdentityTestHost _host = new();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private IOrganizerProfileService Profiles => _host.Get<IOrganizerProfileService>();

    private static OrganizerProfileDetails Details(string name = "KTM Tech Meetups", string? website = "https://ktm.example.com") =>
        new(name, "Monthly meetups for developers.", "https://cdn.example.com/logo.png", "hello@ktm.example.com",
            "+977 1-4412345", website, [new SocialLinkDetails(SocialPlatform.Instagram, "https://instagram.com/ktm")]);

    private async Task<Guid> NewUserAsync(string email = "asha@example.com") => (await _host.RegisterAsync(email)).Id;

    private static async Task<DomainException> FailsAsync(Func<Task> act) =>
        (await act.Should().ThrowAsync<DomainException>()).Which;

    [Fact]
    public async Task A_user_has_no_profile_until_they_create_one()
    {
        var userId = await NewUserAsync();

        (await FailsAsync(() => Profiles.GetMineAsync(userId, CancellationToken.None)))
            .Code.Should().Be(ErrorCodes.OrganizerProfileNotFound);
    }

    [Fact]
    public async Task Create_stores_the_profile_and_returns_the_owner_view()
    {
        var userId = await NewUserAsync();

        var created = await Profiles.CreateAsync(userId, Details(), CancellationToken.None);

        created.Profile.DisplayName.Should().Be("KTM Tech Meetups");
        created.Profile.SocialLinks.Should().Equal(new SocialLinkView(SocialPlatform.Instagram, "https://instagram.com/ktm"));
        created.Profile.MemberSince.Should().Be(_host.Clock.Now);
        created.UpdatedAtUtc.Should().BeNull();
        (await Profiles.GetMineAsync(userId, CancellationToken.None)).Should().BeEquivalentTo(created);
    }

    [Fact]
    public async Task Each_user_can_create_only_one_profile()
    {
        var userId = await NewUserAsync();
        await Profiles.CreateAsync(userId, Details(), CancellationToken.None);

        var error = await FailsAsync(() => Profiles.CreateAsync(userId, Details("Second"), CancellationToken.None));

        error.Code.Should().Be(ErrorCodes.OrganizerProfileExists);
        error.Type.Should().Be(ErrorType.Conflict);
    }

    [Fact]
    public async Task Invalid_details_are_rejected_without_creating_anything()
    {
        var userId = await NewUserAsync();

        var error = await FailsAsync(() => Profiles.CreateAsync(userId, Details(website: "javascript:alert(1)"), CancellationToken.None));

        error.Errors.Should().ContainKey("websiteUrl");
        (await FailsAsync(() => Profiles.GetMineAsync(userId, CancellationToken.None)))
            .Code.Should().Be(ErrorCodes.OrganizerProfileNotFound);
    }

    [Fact]
    public async Task Update_replaces_fields_and_records_when()
    {
        var userId = await NewUserAsync();
        var created = await Profiles.CreateAsync(userId, Details(), CancellationToken.None);
        _host.Clock.Advance(TimeSpan.FromHours(2));

        var updated = await Profiles.UpdateAsync(
            userId, new OrganizerProfileDetails("KTM Devs", null, null, null, null, null, null), CancellationToken.None);

        updated.Profile.Id.Should().Be(created.Profile.Id);
        updated.Profile.DisplayName.Should().Be("KTM Devs");
        updated.Profile.WebsiteUrl.Should().BeNull("omitted optional fields are cleared");
        updated.Profile.SocialLinks.Should().BeEmpty();
        updated.UpdatedAtUtc.Should().Be(_host.Clock.Now);
    }

    [Fact]
    public async Task Updating_without_a_profile_says_so()
    {
        var userId = await NewUserAsync();

        (await FailsAsync(() => Profiles.UpdateAsync(userId, Details(), CancellationToken.None)))
            .Code.Should().Be(ErrorCodes.OrganizerProfileNotFound);
    }

    [Fact]
    public async Task Anyone_can_read_the_public_profile_by_id()
    {
        var userId = await NewUserAsync();
        var created = await Profiles.CreateAsync(userId, Details(), CancellationToken.None);

        var visible = await Profiles.GetPublicAsync(created.Profile.Id, CancellationToken.None);

        visible.Should().BeEquivalentTo(created.Profile);
    }

    [Theory]
    [InlineData(UserStatus.Suspended)]
    [InlineData(UserStatus.Deactivated)]
    public async Task Profiles_of_inactive_accounts_are_hidden_like_missing_ones(UserStatus status)
    {
        var userId = await NewUserAsync();
        var created = await Profiles.CreateAsync(userId, Details(), CancellationToken.None);
        var user = (await _host.Users.FindByIdAsync(userId.ToString()))!;
        user.Status = status;
        await _host.Users.UpdateAsync(user);

        var hidden = await FailsAsync(() => Profiles.GetPublicAsync(created.Profile.Id, CancellationToken.None));
        var missing = await FailsAsync(() => Profiles.GetPublicAsync(Guid.NewGuid(), CancellationToken.None));

        hidden.Code.Should().Be(missing.Code).And.Be(ErrorCodes.NotFound);
        hidden.Message.Should().Be(missing.Message);
    }

    [Fact]
    public async Task Users_cannot_reach_each_others_profiles_through_the_owner_operations()
    {
        var asha = await NewUserAsync();
        var bikash = await NewUserAsync("bikash@example.com");
        await Profiles.CreateAsync(asha, Details("Asha's Events"), CancellationToken.None);

        (await FailsAsync(() => Profiles.GetMineAsync(bikash, CancellationToken.None)))
            .Code.Should().Be(ErrorCodes.OrganizerProfileNotFound);
        await Profiles.CreateAsync(bikash, Details("Bikash's Events"), CancellationToken.None);

        (await Profiles.GetMineAsync(asha, CancellationToken.None)).Profile.DisplayName.Should().Be("Asha's Events");
    }
}
