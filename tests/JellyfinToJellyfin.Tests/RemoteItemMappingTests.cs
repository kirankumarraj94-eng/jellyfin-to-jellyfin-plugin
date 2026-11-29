using JellyfinToJellyfin.Services.Playback;
using Xunit;

namespace JellyfinToJellyfin.Tests;

public sealed class RemoteItemMappingTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "j2j-mapping-tests",
        Guid.NewGuid().ToString("N"));

    private readonly RemoteItemMappingStore _store = new();

    public RemoteItemMappingTests()
    {
        Directory.CreateDirectory(_directory);
    }

    private static RemoteItemMapping CreateMapping(
        string instanceId = "remote-fixture",
        string mediaKind = "video",
        int schemaVersion = 1,
        string remoteItemId =
            "af4f63fa7397c7a484f34706be604a27",
        string remoteLibraryId =
            "8aff91ba636a4f02a38c29e9547a5b5c")
    {
        return new RemoteItemMapping
        {
            SchemaVersion = schemaVersion,
            InstanceId = instanceId,
            RemoteItemId = remoteItemId,
            RemoteLibraryId = remoteLibraryId,
            MediaKind = mediaKind
        };
    }

    [Fact]
    public void AcceptsValidMapping()
    {
        Assert.True(CreateMapping().IsValid());
    }

    [Theory]
    [InlineData("")]
    [InlineData("../remote")]
    [InlineData("remote/server")]
    [InlineData("remote server")]
    [InlineData("remote\\server")]
    public void RejectsInvalidInstanceId(string instanceId)
    {
        Assert.False(
            CreateMapping(instanceId: instanceId).IsValid());
    }

    [Theory]
    [InlineData("")]
    [InlineData("invalid-id")]
    [InlineData("00000000000000000000000000000000")]
    public void RejectsInvalidRemoteItemId(string itemId)
    {
        Assert.False(
            CreateMapping(remoteItemId: itemId).IsValid());
    }

    [Theory]
    [InlineData("")]
    [InlineData("invalid-library")]
    [InlineData("00000000000000000000000000000000")]
    public void RejectsInvalidRemoteLibraryId(string libraryId)
    {
        Assert.False(
            CreateMapping(remoteLibraryId: libraryId).IsValid());
    }

    [Theory]
    [InlineData("")]
    [InlineData("unknown")]
    [InlineData("Video")]
    public void RejectsInvalidMediaKind(string mediaKind)
    {
        Assert.False(
            CreateMapping(mediaKind: mediaKind).IsValid());
    }

    [Fact]
    public void AcceptsAudioMapping()
    {
        Assert.True(
            CreateMapping(mediaKind: "audio").IsValid());
    }

    [Fact]
    public void RejectsUnknownSchemaVersion()
    {
        Assert.False(
            CreateMapping(schemaVersion: 2).IsValid());
    }

    [Fact]
    public async Task WritesAndReadsMapping()
    {
        var path = Path.Combine(_directory, "movie.strm");

        var original = CreateMapping();

        await _store.WriteAsync(path, original);

        var result = await _store.ReadAsync(path);

        Assert.NotNull(result);
        Assert.Equal(original.InstanceId, result!.InstanceId);
        Assert.Equal(original.RemoteItemId, result.RemoteItemId);
        Assert.Equal(
            original.RemoteLibraryId,
            result.RemoteLibraryId);
        Assert.Equal(original.MediaKind, result.MediaKind);
        Assert.Equal(original.SchemaVersion, result.SchemaVersion);
    }

    [Fact]
    public async Task ReplacesExistingMapping()
    {
        var path = Path.Combine(_directory, "movie.strm");

        await _store.WriteAsync(
            path,
            CreateMapping(instanceId: "server1"));

        await _store.WriteAsync(
            path,
            CreateMapping(instanceId: "server2"));

        var result = await _store.ReadAsync(path);

        Assert.NotNull(result);
        Assert.Equal("server2", result!.InstanceId);
        Assert.Empty(
            Directory.GetFiles(_directory, "*.tmp"));
    }

    [Fact]
    public async Task MissingMappingReturnsNull()
    {
        var path = Path.Combine(_directory, "missing.strm");

        Assert.Null(await _store.ReadAsync(path));
    }

    [Fact]
    public async Task CorruptedMappingReturnsNull()
    {
        var path = Path.Combine(_directory, "movie.strm");

        await File.WriteAllTextAsync(
            RemoteItemMappingStore.GetMappingPath(path),
            "{invalid-json");

        Assert.Null(await _store.ReadAsync(path));
    }

    [Fact]
    public async Task OversizedMappingReturnsNull()
    {
        var path = Path.Combine(_directory, "movie.strm");

        await File.WriteAllTextAsync(
            RemoteItemMappingStore.GetMappingPath(path),
            new string('x', 20 * 1024));

        Assert.Null(await _store.ReadAsync(path));
    }

    [Fact]
    public async Task RejectsInvalidMappingOnWrite()
    {
        var path = Path.Combine(_directory, "movie.strm");

        await Assert.ThrowsAsync<ArgumentException>(
            () => _store.WriteAsync(
                path,
                CreateMapping(instanceId: "../invalid")));
    }

    [Fact]
    public void RejectsNonStrmPaths()
    {
        Assert.Throws<ArgumentException>(
            () => RemoteItemMappingStore.GetMappingPath(
                "/media/movie.mkv"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
