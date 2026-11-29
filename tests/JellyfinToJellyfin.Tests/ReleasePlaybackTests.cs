using System.Text.Json;
using JellyfinToJellyfin.Configuration;
using JellyfinToJellyfin.Services;
using JellyfinToJellyfin.Services.Playback;
using JellyfinToJellyfin.Services.Remote;
using Microsoft.Extensions.Logging.Abstractions;

namespace JellyfinToJellyfin.Tests;

public sealed class ReleasePlaybackTests
{
    private const string RemoteId = "af4f63fa7397c7a484f34706be604a27";
    private const string LibraryId = "11111111111111111111111111111111";

    [Fact]
    public void ProtectedDirectProducesOnlyAnExternalPath()
    {
        var id = Guid.NewGuid();
        var response = ProtectedDirectPlayback.Build(id, 100, "https://media.test/{itemId}.m3u8",
            new RemoteItemMapping { RemoteItemId = RemoteId, MediaKind = "video" }, null);
        Assert.NotNull(response);
        var source = Assert.Single(response.MediaSources);
        Assert.Equal($"https://media.test/{RemoteId}.m3u8", source.Path);
        Assert.Equal(id.ToString("N"), source.Id);
        Assert.Equal("m3u8", source.Container);
        Assert.Null(source.TranscodingUrl);
        Assert.True(source.SupportsDirectPlay && source.IsRemote);
        Assert.False(source.SupportsDirectStream || source.SupportsTranscoding || source.SupportsProbing);
        Assert.Empty(source.RequiredHttpHeaders);
    }

    [Theory]
    [InlineData("{}", ".unknown")]
    [InlineData("{\"EnableDirectPlay\":false}", ".mp4")]
    [InlineData("{\"AudioStreamIndex\":0}", ".mp4")]
    [InlineData("{\"SubtitleStreamIndex\":1}", ".mp4")]
    [InlineData("{\"AlwaysBurnInSubtitleWhenTranscoding\":true}", ".mp4")]
    public void ProtectedDirectRejectsUnsupportedRequests(string request, string extension)
    {
        using var document = JsonDocument.Parse(request);
        Assert.Null(ProtectedDirectPlayback.Build(Guid.NewGuid(), null, "https://media.test/{itemId}" + extension,
            new RemoteItemMapping { RemoteItemId = RemoteId, MediaKind = "video" }, document.RootElement));
    }

    [Theory]
    [InlineData("Direct", "http://local-jellyfin.test:8096/JellyfinToJellyfin/direct-unavailable")]
    [InlineData("Proxy", "http://local-jellyfin.test:8096/JellyfinToJellyfin/stream/source/" + RemoteId + "?k=video&j2jLink=")]
    public async Task SyncWritesProtectedMirrorUrl(string mode, string expected)
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            using var client = new RemoteJellyfinClient("https://media.test", "user", "secret");
            var generator = new MirrorGenerator(client, "source", "http://local-jellyfin.test:8096", false, false,
                NullLogger.Instance, mode, "https://media.test/{itemId}.mp4", LibraryId,
                protectDirectBandwidth: true, proxyLinkKey: new string('A', 64));
            await generator.GenerateAsync([new RemoteItem { Id = RemoteId, Name = "Movie", Type = "Movie" }], root, default);
            var path = Assert.Single(Directory.GetFiles(root, "*.strm", SearchOption.AllDirectories));
            var url = await File.ReadAllTextAsync(path);
            Assert.StartsWith(expected, url, StringComparison.Ordinal);
            if (mode == "Proxy")
            {
                var key = new string('A', 64);
                var signature = url[expected.Length..];
                Assert.True(ProxyMirrorLink.IsValid(key, "source", RemoteId, "video", signature));
                Assert.False(ProxyMirrorLink.IsValid(key, "source", RemoteId, "audio", signature));
                Assert.False(ProxyMirrorLink.IsValid(key, "other", RemoteId, "video", signature));
                Assert.False(ProxyMirrorLink.IsValid(key, "source", LibraryId, "video", signature));
                Assert.False(ProxyMirrorLink.IsValid(new string('B', 64), "source", RemoteId, "video", signature));
                Assert.DoesNotContain(key, JsonSerializer.Serialize(new SourceInstance { ProxyLinkKey = key }));
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void MirrorDirectoriesCannotCrossExistingSymlinks()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var realPath = Directory.CreateDirectory(Path.Combine(root.FullName, "outside")).FullName;
            var link = Path.Combine(root.FullName, "link");
            Directory.CreateSymbolicLink(link, realPath);
            Assert.Throws<IOException>(() => MirrorGenerator.CreateMirrorDirectory(Path.Combine(link, "child")));
            Assert.False(Directory.Exists(Path.Combine(realPath, "child")));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("https://remote.test/jellyfin", true)]
    [InlineData("http://192.168.1.10:8096", true)]
    [InlineData("file:///tmp/server", false)]
    [InlineData("https://account:password@remote.test", false)]
    [InlineData("https://remote.test?query", false)]
    [InlineData("https://remote.test#fragment", false)]
    public void RemoteServerUrlRejectsUnsafeComponents(string url, bool expected)
        => Assert.Equal(expected, RemoteJellyfinClient.IsValidServerUrl(url));
}
