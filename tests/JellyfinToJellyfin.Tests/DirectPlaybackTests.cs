using JellyfinToJellyfin.Configuration;
using JellyfinToJellyfin.Services;
using JellyfinToJellyfin.Services.Remote;
using Microsoft.Extensions.Logging.Abstractions;

namespace JellyfinToJellyfin.Tests;

public sealed class DirectPlaybackTests
{
    [Fact]
    public void BuildsDirectVideoUrl()
    {
        Assert.Equal(
            "https://media.example.com/video/movie1",
            DirectPlaybackUrl.Build(
                "https://media.example.com/{kind}/{itemId}",
                "movie1", "video"));
    }

    [Fact]
    public void BuildsDirectAudioUrl()
    {
        Assert.Equal(
            "https://media.example.com/audio/track1",
            DirectPlaybackUrl.Build(
                "https://media.example.com/{kind}/{itemId}",
                "track1", "audio"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("http://media.example.com/{itemId}")]
    [InlineData("https://media.example.com/movie")]
    [InlineData("https://user:password@media.example.com/{itemId}")]
    [InlineData("https://media.example.com/{itemId}?api_key=secret")]
    [InlineData("https://media.example.com/{itemId}#fragment")]
    [InlineData("https://media.example.com/{itemId}/{unknown}")]
    public void RejectsInvalidTemplates(string template)
    {
        Assert.Throws<ArgumentException>(() =>
            DirectPlaybackUrl.Build(
                template, "movie1", "video"));
    }

    [Theory]
    [InlineData("https://{itemId}.example.com/video")]
    [InlineData("https://{kind}.example.com/{itemId}")]
    [InlineData("https://media.example.com")]
    public void RejectsInvalidTemplatePaths(string template)
    {
        Assert.Throws<ArgumentException>(() =>
            DirectPlaybackUrl.Build(
                template, "movie1", "video"));
    }

    [Theory]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("")]
    [InlineData("movie\\n1")]
    [InlineData("movie/1")]
    [InlineData("movie\t1")]
    [InlineData("movie\r1")]
    [InlineData("movie\n1")]
    public void RejectsInvalidItemIdentifiers(string itemId)
    {
        Assert.Throws<ArgumentException>(() =>
            DirectPlaybackUrl.Build(
                "https://media.example.com/{itemId}",
                itemId, "video"));
    }





    [Fact]
    public void DefaultPlaybackModeRemainsProxy()
    {
        Assert.Equal("Proxy", new SourceInstance().PlaybackMode);
    }

    [Fact]
    public void RejectsUnknownPlaybackMode()
    {
        Assert.False(
            DirectPlaybackUrl.IsValidMode("Unknown"));
    }

    [Theory]
    [InlineData("http://local:8096/")]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(null)]
    public async Task DirectModeWritesExternalStrm(
        string? localBaseUrl)
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "j2j-direct-tests",
            Guid.NewGuid().ToString("N"));

        try
        {
            Directory.CreateDirectory(root);

            using var client = new RemoteJellyfinClient(
                "https://remote.invalid",
                "test-user",
                "test-password");

            var generator = new MirrorGenerator(
                client,
                "inst1",
                localBaseUrl!,
                false,
                false,
                NullLogger.Instance,
                "Direct",
                "https://media.example.com/{kind}/{itemId}");

            var movie = new RemoteItem
            {
                Id = "movie1",
                Name = "Direct Test",
                Type = "Movie",
                ProductionYear = 2026
            };

            await generator.GenerateAsync(
                new[] { movie },
                root,
                CancellationToken.None);

            var strm = Assert.Single(
                Directory.GetFiles(
                    root, "*.strm",
                    SearchOption.AllDirectories));

            var content = await File.ReadAllTextAsync(strm);

            Assert.Equal(
                "https://media.example.com/video/movie1",
                content);

            Assert.DoesNotContain("test-password", content);
            Assert.DoesNotContain("JellyfinToJellyfin/stream", content);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }
}
