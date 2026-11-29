using JellyfinToJellyfin.Configuration;
using JellyfinToJellyfin.Services.Playback;
using Xunit;

namespace JellyfinToJellyfin.Tests;

public sealed class RemoteItemResolverTests : IDisposable
{
    private const string ItemId =
        "af4f63fa7397c7a484f34706be604a27";

    private const string LibraryId =
        "11111111111111111111111111111111";

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "j2j-resolver-tests",
        Guid.NewGuid().ToString("N"));

    private readonly RemoteItemMappingStore _store = new();

    private readonly RemoteItemResolver _resolver;

    public RemoteItemResolverTests()
    {
        Directory.CreateDirectory(_root);
        _resolver = new RemoteItemResolver(_store);
    }

    private SourceInstance CreateInstance(
        string id = "remote-fixture",
        bool enabled = true,
        bool libraryEnabled = true)
    {
        return new SourceInstance
        {
            Id = id,
            Name = id,
            Enabled = enabled,
            BasePath = Path.Combine(_root, id),
            BaseUrl = "https://remote.example.com",
            Libraries = new List<LibraryMapping>
            {
                new()
                {
                    RemoteLibraryId = LibraryId,
                    RemoteLibraryName = "Movies",
                    FolderName = "English",
                    Enabled = libraryEnabled
                }
            }
        };
    }

    private PluginConfiguration CreateConfiguration(
        params SourceInstance[] instances)
    {
        return new PluginConfiguration
        {
            DefaultBasePath = _root,
            Instances = instances.ToList()
        };
    }

    private async Task<string> CreateMediaAsync(
        SourceInstance instance,
        string? mappedInstanceId = null,
        string? mappedLibraryId = null,
        bool writeMapping = true)
    {
        var directory = Path.Combine(
            instance.BasePath!,
            "English",
            "Test Movie");

        Directory.CreateDirectory(directory);

        var path = Path.Combine(directory, "movie.strm");

        await File.WriteAllTextAsync(
            path,
            "https://media.example.com/movie.mp4");

        if (writeMapping)
        {
            await _store.WriteAsync(
                path,
                new RemoteItemMapping
                {
                    InstanceId =
                        mappedInstanceId ?? instance.Id,
                    RemoteItemId = ItemId,
                    RemoteLibraryId =
                        mappedLibraryId ?? LibraryId,
                    MediaKind = "video"
                });
        }

        return path;
    }

    [Fact]
    public async Task ResolvesValidRemoteItem()
    {
        var instance = CreateInstance();
        var path = await CreateMediaAsync(instance);

        var result = await _resolver.ResolveAsync(
            path,
            CreateConfiguration(instance));

        Assert.Equal(
            RemoteItemResolutionStatus.Resolved,
            result.Status);

        Assert.Equal(ItemId, result.Mapping!.RemoteItemId);
        Assert.Same(instance, result.Instance);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("relative/movie.strm")]
    [InlineData("/media/local/movie.mkv")]
    public async Task IgnoresUnmanagedMedia(string? path)
    {
        var result = await _resolver.ResolveAsync(
            path,
            CreateConfiguration(CreateInstance()));

        Assert.Equal(
            RemoteItemResolutionStatus.NotManaged,
            result.Status);
    }

    [Fact]
    public async Task IgnoresStrmOutsideManagedDirectory()
    {
        var path = Path.Combine(_root, "local.strm");

        await File.WriteAllTextAsync(path, "test");

        var result = await _resolver.ResolveAsync(
            path,
            CreateConfiguration(CreateInstance()));

        Assert.Equal(
            RemoteItemResolutionStatus.NotManaged,
            result.Status);
    }

    [Fact]
    public async Task RejectsDisabledInstance()
    {
        var instance = CreateInstance(enabled: false);
        var path = await CreateMediaAsync(instance);

        var result = await _resolver.ResolveAsync(
            path,
            CreateConfiguration(instance));

        Assert.Equal(
            RemoteItemResolutionStatus.Rejected,
            result.Status);
    }

    [Fact]
    public async Task RejectsDisabledLibrary()
    {
        var instance = CreateInstance(libraryEnabled: false);
        var path = await CreateMediaAsync(instance);

        var result = await _resolver.ResolveAsync(
            path,
            CreateConfiguration(instance));

        Assert.Equal(
            RemoteItemResolutionStatus.Rejected,
            result.Status);
    }

    [Fact]
    public async Task RejectsMissingMapping()
    {
        var instance = CreateInstance();

        var path = await CreateMediaAsync(
            instance,
            writeMapping: false);

        var result = await _resolver.ResolveAsync(
            path,
            CreateConfiguration(instance));

        Assert.Equal(
            RemoteItemResolutionStatus.Rejected,
            result.Status);
    }

    [Fact]
    public async Task RejectsCorruptedMapping()
    {
        var instance = CreateInstance();
        var path = await CreateMediaAsync(instance);

        await File.WriteAllTextAsync(
            path + ".j2j.json",
            "{invalid");

        var result = await _resolver.ResolveAsync(
            path,
            CreateConfiguration(instance));

        Assert.Equal(
            RemoteItemResolutionStatus.Rejected,
            result.Status);
    }

    [Fact]
    public async Task RejectsIncorrectInstance()
    {
        var instance = CreateInstance();

        var path = await CreateMediaAsync(
            instance,
            mappedInstanceId: "other-server");

        var result = await _resolver.ResolveAsync(
            path,
            CreateConfiguration(instance));

        Assert.Equal(
            RemoteItemResolutionStatus.Rejected,
            result.Status);
    }

    [Fact]
    public async Task RejectsIncorrectLibrary()
    {
        var instance = CreateInstance();

        var path = await CreateMediaAsync(
            instance,
            mappedLibraryId:
                "22222222222222222222222222222222");

        var result = await _resolver.ResolveAsync(
            path,
            CreateConfiguration(instance));

        Assert.Equal(
            RemoteItemResolutionStatus.Rejected,
            result.Status);
    }

    [Fact]
    public async Task ResolvesMultipleRemoteServers()
    {
        var first = CreateInstance("remote-fixture");
        var second = CreateInstance("friend2");

        var firstPath = await CreateMediaAsync(first);
        var secondPath = await CreateMediaAsync(second);

        var configuration =
            CreateConfiguration(first, second);

        var firstResult = await _resolver.ResolveAsync(
            firstPath, configuration);

        var secondResult = await _resolver.ResolveAsync(
            secondPath, configuration);

        Assert.Equal(
            RemoteItemResolutionStatus.Resolved,
            firstResult.Status);

        Assert.Equal(
            RemoteItemResolutionStatus.Resolved,
            secondResult.Status);

        Assert.Equal("remote-fixture", firstResult.Instance!.Id);
        Assert.Equal("friend2", secondResult.Instance!.Id);
    }

    [Fact]
    public async Task RejectsAmbiguousLibraryDirectories()
    {
        var first = CreateInstance("remote-fixture");
        var second = CreateInstance("friend2");

        second.BasePath = first.BasePath;

        var path = await CreateMediaAsync(first);

        var result = await _resolver.ResolveAsync(
            path,
            CreateConfiguration(first, second));

        Assert.Equal(
            RemoteItemResolutionStatus.Rejected,
            result.Status);
    }

    [Fact]
    public async Task RejectsDuplicateInstanceIdentifiers()
    {
        var first = CreateInstance("remote-fixture");
        var second = CreateInstance("remote-fixture");

        second.BasePath = Path.Combine(_root, "other");

        var path = await CreateMediaAsync(first);

        var result = await _resolver.ResolveAsync(
            path,
            CreateConfiguration(first, second));

        Assert.Equal(
            RemoteItemResolutionStatus.Rejected,
            result.Status);
    }

    [Fact]
    public async Task RejectsMissingStrm()
    {
        var instance = CreateInstance();
        var path = await CreateMediaAsync(instance);

        File.Delete(path);

        var result = await _resolver.ResolveAsync(
            path,
            CreateConfiguration(instance));

        Assert.Equal(
            RemoteItemResolutionStatus.Rejected,
            result.Status);
    }

    [Fact]
    public async Task RejectsSymbolicLinkMapping()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var instance = CreateInstance();
        var path = await CreateMediaAsync(instance);

        var mappingPath = path + ".j2j.json";
        var externalPath = Path.Combine(_root, "external.json");

        File.Move(mappingPath, externalPath);

        File.CreateSymbolicLink(
            mappingPath,
            externalPath);

        var result = await _resolver.ResolveAsync(
            path,
            CreateConfiguration(instance));

        Assert.Equal(
            RemoteItemResolutionStatus.Rejected,
            result.Status);
    }

    [Fact]
    public async Task IgnoresSimilarDirectoryPrefix()
    {
        var instance = CreateInstance();

        var directory = Path.Combine(
            instance.BasePath!,
            "English-Other");

        Directory.CreateDirectory(directory);

        var path = Path.Combine(directory, "movie.strm");

        await File.WriteAllTextAsync(path, "test");

        var result = await _resolver.ResolveAsync(
            path,
            CreateConfiguration(instance));

        Assert.Equal(
            RemoteItemResolutionStatus.NotManaged,
            result.Status);
    }

    [Fact]
    public async Task HonorsCancellation()
    {
        using var cts = new CancellationTokenSource();

        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _resolver.ResolveAsync(
                "/media/movie.strm",
                CreateConfiguration(CreateInstance()),
                cts.Token));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
