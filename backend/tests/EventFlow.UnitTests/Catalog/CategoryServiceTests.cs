using EventFlow.Application.Catalog;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common;
using EventFlow.Domain.Common.Errors;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;

namespace EventFlow.UnitTests.Catalog;

public sealed class CategoryServiceTests : IAsyncDisposable
{
    private readonly IdentityTestHost _host = new();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private ICategoryService Categories => _host.Get<ICategoryService>();

    private static CategoryDetails Details(
        string? name = "Photography", string? slug = null, string? description = "Photo walks and workshops.",
        int sortOrder = 55, bool isActive = true) =>
        new(name, slug, description, sortOrder, isActive);

    private static async Task<DomainException> FailsAsync(Func<Task> act) =>
        (await act.Should().ThrowAsync<DomainException>()).Which;

    // ---- Seed data ---------------------------------------------------------------------------

    [Fact]
    public async Task The_starter_categories_are_listed_publicly_in_display_order()
    {
        await _host.SeedAsync();

        var list = await Categories.ListActiveAsync(CancellationToken.None);

        list.Should().HaveCount(11);
        list[0].Name.Should().Be("Technology");
        list[^1].Name.Should().Be("Other", "'Other' sorts last");
    }

    // ---- Create ------------------------------------------------------------------------------

    [Fact]
    public async Task Create_derives_the_slug_and_trims_values()
    {
        var created = await Categories.CreateAsync(Details(name: "  Film & Photography  ", description: "  Shoots.  "), CancellationToken.None);

        created.Name.Should().Be("Film & Photography");
        created.Slug.Should().Be("film-photography");
        created.Description.Should().Be("Shoots.");
        created.IsActive.Should().BeTrue();
        created.CreatedAtUtc.Should().Be(_host.Clock.Now);
    }

    [Fact]
    public async Task An_explicit_slug_is_kept()
        => (await Categories.CreateAsync(Details(slug: "photo"), CancellationToken.None)).Slug.Should().Be("photo");

    [Theory]
    [InlineData("photography")]
    [InlineData("PHOTOGRAPHY")]
    [InlineData(" Photography ")]
    public async Task Names_are_unique_regardless_of_case(string duplicate)
    {
        await Categories.CreateAsync(Details(), CancellationToken.None);

        var error = await FailsAsync(() => Categories.CreateAsync(Details(name: duplicate, slug: "different"), CancellationToken.None));

        error.Code.Should().Be(ErrorCodes.CategoryNameTaken);
        error.Type.Should().Be(ErrorType.Conflict);
        error.Errors.Should().ContainKey("name");
    }

    [Fact]
    public async Task Slugs_are_unique()
    {
        await Categories.CreateAsync(Details(), CancellationToken.None);

        var error = await FailsAsync(() => Categories.CreateAsync(Details(name: "Photo Club", slug: "photography"), CancellationToken.None));

        error.Code.Should().Be(ErrorCodes.CategorySlugTaken);
        error.Errors.Should().ContainKey("slug");
    }

    [Fact]
    public async Task Names_without_latin_letters_need_an_explicit_slug()
    {
        var error = await FailsAsync(() => Categories.CreateAsync(Details(name: "संगीत"), CancellationToken.None));
        error.Errors.Should().ContainKey("slug");

        var created = await Categories.CreateAsync(Details(name: "संगीत", slug: "sangeet"), CancellationToken.None);
        created.Name.Should().Be("संगीत");
    }

    [Fact]
    public async Task Invalid_fields_are_reported_together()
    {
        var error = await FailsAsync(() => Categories.CreateAsync(
            Details(name: "X", slug: "Not A Slug", description: new string('d', 301), sortOrder: -1), CancellationToken.None));

        error.Errors.Keys.Should().BeEquivalentTo("name", "slug", "description", "sortOrder");
    }

    // ---- Update and deactivation ---------------------------------------------------------------

    [Fact]
    public async Task Update_changes_fields_and_records_when()
    {
        var created = await Categories.CreateAsync(Details(), CancellationToken.None);
        _host.Clock.Advance(TimeSpan.FromMinutes(5));

        var updated = await Categories.UpdateAsync(
            created.Id, Details(name: "Photography & Film", slug: "photography", sortOrder: 5), CancellationToken.None);

        updated.Name.Should().Be("Photography & Film");
        updated.Slug.Should().Be("photography", "an explicit slug survives a rename");
        updated.SortOrder.Should().Be(5);
        updated.UpdatedAtUtc.Should().Be(_host.Clock.Now);
    }

    [Fact]
    public async Task A_category_can_keep_its_own_name_and_slug_on_update()
    {
        var created = await Categories.CreateAsync(Details(), CancellationToken.None);

        var act = () => Categories.UpdateAsync(created.Id, Details(description: "New text."), CancellationToken.None);

        await act.Should().NotThrowAsync("uniqueness checks must ignore the category itself");
    }

    [Fact]
    public async Task Renaming_onto_another_categorys_name_is_refused()
    {
        await Categories.CreateAsync(Details(name: "Photography"), CancellationToken.None);
        var film = await Categories.CreateAsync(Details(name: "Film"), CancellationToken.None);

        (await FailsAsync(() => Categories.UpdateAsync(film.Id, Details(name: "photography", slug: "film"), CancellationToken.None)))
            .Code.Should().Be(ErrorCodes.CategoryNameTaken);
    }

    [Fact]
    public async Task Deactivated_categories_disappear_from_the_public_list_but_not_the_admin_list()
    {
        var created = await Categories.CreateAsync(Details(), CancellationToken.None);

        await Categories.UpdateAsync(created.Id, Details(isActive: false), CancellationToken.None);

        (await Categories.ListActiveAsync(CancellationToken.None)).Should().NotContain(c => c.Id == created.Id);
        (await Categories.ListAllAsync(CancellationToken.None)).Should().ContainSingle(c => c.Id == created.Id && !c.IsActive);
    }

    [Fact]
    public async Task Updating_an_unknown_category_is_not_found()
        => (await FailsAsync(() => Categories.UpdateAsync(Guid.NewGuid(), Details(), CancellationToken.None)))
            .Type.Should().Be(ErrorType.NotFound);

    [Fact]
    public async Task Public_list_orders_by_sort_order_then_name()
    {
        await Categories.CreateAsync(Details(name: "Zebra", sortOrder: 1), CancellationToken.None);
        await Categories.CreateAsync(Details(name: "Alpha", sortOrder: 1), CancellationToken.None);
        await Categories.CreateAsync(Details(name: "First", sortOrder: 0), CancellationToken.None);

        (await Categories.ListActiveAsync(CancellationToken.None)).Select(c => c.Name)
            .Should().Equal("First", "Alpha", "Zebra");
    }

    [Fact]
    public void Seeded_slugs_match_their_names_and_are_unique()
    {
        var seed = typeof(EventFlow.Infrastructure.Persistence.AppDbContext).Assembly
            .GetType("EventFlow.Infrastructure.Persistence.Configurations.Catalog.CategorySeed")!
            .GetField("All")!.GetValue(null)!;
        var categories = (EventCategory[])seed;

        categories.Should().HaveCount(11);
        categories.Select(c => c.Slug).Should().OnlyHaveUniqueItems();
        categories.Select(c => c.Id).Should().OnlyHaveUniqueItems();
        categories.Should().AllSatisfy(c =>
        {
            c.Slug.Should().Be(Slug.From(c.Name, EventCategory.SlugMaxLength));
            c.NormalizedName.Should().Be(c.Name.ToUpperInvariant());
            c.IsActive.Should().BeTrue();
        });
    }
}
