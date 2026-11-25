using EventFlow.Application.Catalog;
using EventFlow.Application.Media;
using EventFlow.Domain.Common.Errors;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;

namespace EventFlow.UnitTests.Media;

public sealed class EventMediaServiceTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");

    private readonly IdentityTestHost _host = new();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private IEventMediaService Media => _host.Get<IEventMediaService>();

    private InMemoryFileStorage Files => (InMemoryFileStorage)_host.Get<IFileStorage>();

    private async Task<(Guid Owner, OrganizerEventView Event)> EventAsync()
    {
        await _host.SeedAsync();
        var owner = (await _host.RegisterAsync()).Id;
        var created = await _host.Get<IOrganizerEventService>().CreateDraftAsync(
            owner, EventDraftTests.Valid(categoryId: Technology), CancellationToken.None);
        return (owner, created);
    }

    private static MemoryStream File(byte[] bytes) => new(bytes);

    private static async Task<DomainException> FailsAsync(Func<Task> act) =>
        (await act.Should().ThrowAsync<DomainException>()).Which;

    [Fact]
    public async Task A_cover_is_stored_under_a_random_key_and_shown_on_the_event()
    {
        var (owner, e) = await EventAsync();

        var cover = await Media.SetCoverAsync(owner, e.Id, File(TestImages.Png(1600, 900)), CancellationToken.None);

        cover.Url.Should().MatchRegex($"^/api/v1/media/events/{e.Id:N}/[0-9a-f]{{32}}\\.png$");
        cover.Width.Should().Be(1600);
        Files.Keys.Should().ContainSingle();
        (await _host.Get<IOrganizerEventService>().GetAsync(owner, e.Id, CancellationToken.None))
            .CoverImage!.Url.Should().Be(cover.Url);
    }

    [Fact]
    public async Task Replacing_the_cover_deletes_the_old_file()
    {
        var (owner, e) = await EventAsync();
        var first = await Media.SetCoverAsync(owner, e.Id, File(TestImages.Png()), CancellationToken.None);

        var second = await Media.SetCoverAsync(owner, e.Id, File(TestImages.Jpeg()), CancellationToken.None);

        Files.Keys.Should().ContainSingle().Which.Should().EndWith(".jpg");
        second.Url.Should().NotBe(first.Url);
    }

    [Fact]
    public async Task Removing_the_cover_removes_its_file()
    {
        var (owner, e) = await EventAsync();
        await Media.SetCoverAsync(owner, e.Id, File(TestImages.Png()), CancellationToken.None);

        await Media.RemoveCoverAsync(owner, e.Id, CancellationToken.None);

        Files.Keys.Should().BeEmpty();
        (await _host.Get<IOrganizerEventService>().GetAsync(owner, e.Id, CancellationToken.None)).CoverImage.Should().BeNull();
    }

    [Fact]
    public async Task The_gallery_holds_at_most_ten_images_in_upload_order()
    {
        var (owner, e) = await EventAsync();
        var added = new List<MediaView>();
        for (var i = 0; i < ImageRules.MaxGalleryImages; i++)
        {
            added.Add(await Media.AddGalleryImageAsync(owner, e.Id, File(TestImages.WebPExtended(800 + i, 600)), CancellationToken.None));
        }

        (await FailsAsync(() => Media.AddGalleryImageAsync(owner, e.Id, File(TestImages.Png()), CancellationToken.None)))
            .Code.Should().Be(ErrorCodes.GalleryFull);
        var view = await _host.Get<IOrganizerEventService>().GetAsync(owner, e.Id, CancellationToken.None);
        view.Gallery.Select(g => g.Width).Should().Equal(Enumerable.Range(800, 10));
        Files.Keys.Should().HaveCount(10);
    }

    [Fact]
    public async Task Removing_a_gallery_image_deletes_it_but_another_events_image_id_is_not_found()
    {
        var (owner, e) = await EventAsync();
        var other = await _host.Get<IOrganizerEventService>().CreateDraftAsync(
            owner, EventDraftTests.Valid(title: "Second Event", categoryId: Technology), CancellationToken.None);
        var image = await Media.AddGalleryImageAsync(owner, e.Id, File(TestImages.Png()), CancellationToken.None);

        (await FailsAsync(() => Media.RemoveGalleryImageAsync(owner, other.Id, image.Id, CancellationToken.None)))
            .Type.Should().Be(ErrorType.NotFound);

        await Media.RemoveGalleryImageAsync(owner, e.Id, image.Id, CancellationToken.None);
        Files.Keys.Should().BeEmpty();
    }

    public static TheoryData<string, byte[], string> InvalidUploads() => new()
    {
        { "SVG with script", TestImages.Text("<svg onload='alert(1)'/>"), "JPEG, PNG or WebP" },
        { "HTML renamed", TestImages.Text("<html><script>x</script></html>"), "JPEG, PNG or WebP" },
        { "too small", TestImages.Png(300, 150), "at least 320" },
        { "too wide", TestImages.Png(9000, 600), "too large" },
        { "decompression bomb", TestImages.Png(7999, 7999), "too large" },
        { "over 5 MB", [.. TestImages.Png(), .. new byte[5 * 1024 * 1024]], "at most 5 MB" },
    };

    [Theory]
    [MemberData(nameof(InvalidUploads))]
    public async Task Invalid_files_are_refused_and_nothing_is_stored(string _, byte[] data, string message)
    {
        var (owner, e) = await EventAsync();

        var error = await FailsAsync(() => Media.SetCoverAsync(owner, e.Id, File(data), CancellationToken.None));

        error.Code.Should().Be(ErrorCodes.InvalidImage);
        error.Errors["file"].Single().Should().Contain(message);
        Files.Keys.Should().BeEmpty();
    }

    [Fact]
    public async Task A_missing_file_is_a_field_error()
    {
        var (owner, e) = await EventAsync();

        (await FailsAsync(() => Media.AddGalleryImageAsync(owner, e.Id, null, CancellationToken.None)))
            .Errors.Should().ContainKey("file");
    }

    [Fact]
    public async Task Cancelled_events_take_no_new_images()
    {
        var (owner, e) = await EventAsync();
        await _host.Get<IOrganizerEventService>().CancelAsync(owner, e.Id, "Cancelled because of the strike.", CancellationToken.None);

        (await FailsAsync(() => Media.SetCoverAsync(owner, e.Id, File(TestImages.Png()), CancellationToken.None)))
            .Code.Should().Be(ErrorCodes.EventNotEditable);
    }

    [Fact]
    public async Task Uploading_images_does_not_change_the_events_version()
    {
        var (owner, e) = await EventAsync();

        await Media.SetCoverAsync(owner, e.Id, File(TestImages.Png()), CancellationToken.None);
        await Media.AddGalleryImageAsync(owner, e.Id, File(TestImages.Png()), CancellationToken.None);

        (await _host.Get<IOrganizerEventService>().GetAsync(owner, e.Id, CancellationToken.None))
            .Version.Should().Be(e.Version, "someone editing the details must not get a stale-version error");
    }

    [Fact]
    public async Task The_public_view_shows_the_images()
    {
        var (owner, e) = await EventAsync();
        await Media.SetCoverAsync(owner, e.Id, File(TestImages.Png()), CancellationToken.None);
        await Media.AddGalleryImageAsync(owner, e.Id, File(TestImages.Jpeg()), CancellationToken.None);
        var db = _host.Get<EventFlow.Infrastructure.Persistence.AppDbContext>();
        var evt = db.Events.Single(x => x.Id == e.Id);
        var category = db.EventCategories.Single(c => c.Id == evt.CategoryId);

        var view = EventMappings.ToPublicView(evt, category, db.EventMedia.Where(m => m.EventId == e.Id).ToList());

        view.CoverImage.Should().NotBeNull();
        view.Gallery.Should().ContainSingle();
    }
}
