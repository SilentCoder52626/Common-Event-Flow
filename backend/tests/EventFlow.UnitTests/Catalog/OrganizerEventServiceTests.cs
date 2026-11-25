using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;

namespace EventFlow.UnitTests.Catalog;

public sealed class OrganizerEventServiceTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");

    private readonly IdentityTestHost _host = new();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private IOrganizerEventService Events => _host.Get<IOrganizerEventService>();

    private static EventDraftDetails Draft(string title = "Kathmandu Tech Meetup", int month = 3, Guid? categoryId = null) =>
        EventDraftTests.Valid(title: title, categoryId: categoryId ?? Technology,
            starts: new DateTime(2027, month, 20, 18, 0, 0), ends: new DateTime(2027, month, 20, 21, 0, 0));

    private async Task<Guid> OrganizerAsync(string email = "asha@example.com")
    {
        await _host.SeedAsync();
        return (await _host.RegisterAsync(email)).Id;
    }

    private static async Task<DomainException> FailsAsync(Func<Task> act) =>
        (await act.Should().ThrowAsync<DomainException>()).Which;

    [Fact]
    public async Task Create_returns_the_draft_with_utc_and_local_times()
    {
        var organizer = await OrganizerAsync();

        var created = await Events.CreateDraftAsync(organizer, Draft(), CancellationToken.None);

        created.Status.Should().Be(EventStatus.Draft);
        created.Category.Name.Should().Be("Technology");
        created.StartsAt.Utc.Should().Be(new DateTimeOffset(2027, 3, 20, 12, 15, 0, TimeSpan.Zero));
        created.StartsAt.Local.Should().Be(new DateTimeOffset(2027, 3, 20, 18, 0, 0, new TimeSpan(5, 45, 0)));
        created.StartsAt.Local.Offset.Should().Be(new TimeSpan(5, 45, 0));
        created.CreatedAtUtc.Should().Be(_host.Clock.Now);
    }

    [Fact]
    public async Task The_owner_can_read_their_draft()
    {
        var organizer = await OrganizerAsync();
        var created = await Events.CreateDraftAsync(organizer, Draft(), CancellationToken.None);

        (await Events.GetAsync(organizer, created.Id, CancellationToken.None)).Should().BeEquivalentTo(created);
    }

    [Fact]
    public async Task Other_users_cannot_see_someone_elses_draft()
    {
        var owner = await OrganizerAsync();
        var other = (await _host.RegisterAsync("bikash@example.com")).Id;
        var created = await Events.CreateDraftAsync(owner, Draft(), CancellationToken.None);

        var error = await FailsAsync(() => Events.GetAsync(other, created.Id, CancellationToken.None));

        error.Type.Should().Be(ErrorType.NotFound);
        (await Events.ListAsync(other, new PageRequest(), CancellationToken.None)).TotalCount.Should().Be(0);
    }

    [Fact]
    public async Task Unknown_and_inactive_categories_are_refused()
    {
        var organizer = await OrganizerAsync();
        var categories = _host.Get<ICategoryService>();
        var hidden = await categories.CreateAsync(new CategoryDetails("Hidden Things", null, null, 1, false), CancellationToken.None);

        (await FailsAsync(() => Events.CreateDraftAsync(organizer, Draft(categoryId: Guid.NewGuid()), CancellationToken.None)))
            .Errors.Should().ContainKey("categoryId");
        (await FailsAsync(() => Events.CreateDraftAsync(organizer, Draft(categoryId: hidden.Id), CancellationToken.None)))
            .Errors.Should().ContainKey("categoryId");
    }

    [Fact]
    public async Task My_events_are_listed_soonest_first_with_paging()
    {
        var organizer = await OrganizerAsync();
        foreach (var month in new[] { 6, 3, 9, 4, 5 })
        {
            await Events.CreateDraftAsync(organizer, Draft($"Meetup month {month}", month), CancellationToken.None);
        }

        var first = await Events.ListAsync(organizer, new PageRequest(page: 1, pageSize: 2), CancellationToken.None);
        var last = await Events.ListAsync(organizer, new PageRequest(page: 3, pageSize: 2), CancellationToken.None);

        first.TotalCount.Should().Be(5);
        first.TotalPages.Should().Be(3);
        first.HasNextPage.Should().BeTrue();
        first.Items.Select(e => e.Title).Should().Equal("Meetup month 3", "Meetup month 4");
        last.Items.Select(e => e.Title).Should().Equal("Meetup month 9");
        last.HasNextPage.Should().BeFalse();
    }

    [Theory]
    [InlineData(0, 0, 1, 1)]
    [InlineData(-3, 500, 1, 100)]
    [InlineData(2, 25, 2, 25)]
    public void Page_requests_are_clamped_to_safe_bounds(int page, int size, int expectedPage, int expectedSize)
    {
        var request = new PageRequest(page, size);

        request.Page.Should().Be(expectedPage);
        request.PageSize.Should().Be(expectedSize);
    }
}
