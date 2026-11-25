using EventFlow.Infrastructure.Media;
using FluentAssertions;

namespace EventFlow.UnitTests.Media;

public sealed class LocalFileStorageTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "eventflow-storage-tests", Guid.NewGuid().ToString("N"));
    private readonly LocalFileStorage _storage;

    public LocalFileStorageTests() => _storage = new LocalFileStorage(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task Files_round_trip_and_can_be_deleted()
    {
        const string key = "events/0b6c1f0a1d1e4c519a01000000000001/2f9c8b1e4d6a4f0e9b7c1a2d3e4f5a6b.png";
        await _storage.SaveAsync(key, new MemoryStream([1, 2, 3]), CancellationToken.None);

        await using (var read = await _storage.OpenReadAsync(key, CancellationToken.None))
        {
            using var copy = new MemoryStream();
            await read!.CopyToAsync(copy);
            copy.ToArray().Should().Equal(1, 2, 3);
        }

        await _storage.DeleteAsync(key, CancellationToken.None);
        (await _storage.OpenReadAsync(key, CancellationToken.None)).Should().BeNull();
        await _storage.DeleteAsync(key, CancellationToken.None); // deleting twice is fine
    }

    [Theory]
    [InlineData("../outside.png")]
    [InlineData("events/../../etc/passwd")]
    [InlineData("events/x/../../../secret.png")]
    [InlineData("/etc/hosts.png")]
    [InlineData("events\\x\\y.png")]
    [InlineData("Events/x.png")]
    [InlineData("events/x.svg")]
    [InlineData("events/x.png.exe")]
    [InlineData("events//x.png")]
    [InlineData("")]
    [InlineData(null)]
    public async Task Malformed_or_escaping_keys_are_never_resolved(string? key)
    {
        LocalFileStorage.IsValidKey(key).Should().BeFalse();
        (await _storage.OpenReadAsync(key!, CancellationToken.None)).Should().BeNull();
        var save = () => _storage.SaveAsync(key!, new MemoryStream([1]), CancellationToken.None);
        await save.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public void Generated_keys_are_valid()
        => LocalFileStorage.IsValidKey($"events/{Guid.NewGuid():N}/{Guid.NewGuid():N}.webp").Should().BeTrue();
}
