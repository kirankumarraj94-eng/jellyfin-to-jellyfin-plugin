using JellyfinToJellyfin.Configuration;
using JellyfinToJellyfin.Services;
using JellyfinToJellyfin.Services.Playback;
using JellyfinToJellyfin.Services.Remote;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JellyfinToJellyfin.Tests;

public sealed class RemoteAdaptiveTests
{
    [Theory]
    [InlineData("https://remote.test", true)]
    [InlineData("https://remote.test/jellyfin", true)]
    [InlineData("http://remote.test", false)]
    [InlineData("https://user:password@remote.test", false)]
    [InlineData("https://remote.test?token=secret", false)]
    [InlineData("https://remote.test/#", false)]
    [InlineData("https://remote.test\\somewhere", false)]
    public void AdaptiveUrlRequiresHttpsWithoutEmbeddedCredentials(string url, bool expected)
        => Assert.Equal(expected, RemoteAdaptiveNegotiator.IsValidBaseUrl(url));

    [Theory]
    [InlineData("Videos", "GetVideoStream", true)]
    [InlineData("Videos", "GetVideoStreamByContainer", true)]
    [InlineData("Audio", "GetAudioStream", true)]
    [InlineData("UniversalAudio", "GetUniversalAudioStream", true)]
    [InlineData("DynamicHls", "GetHlsVideoSegment", true)]
    [InlineData("HlsSegment", "GetHlsPlaylistLegacy", true)]
    [InlineData("Library", "GetDownload", true)]
    [InlineData("Subtitle", "GetSubtitle", true)]
    [InlineData("Videos", "GetAdditionalPart", false)]
    [InlineData("HlsSegment", "StopEncodingProcess", false)]
    [InlineData("Session", "ReportPlaybackProgress", false)]
    public void DeliveryGuardTargetsOnlyMediaActions(string controller, string action, bool expected)
        => Assert.Equal(expected, PlaybackProbeActionFilter.IsMediaDeliveryAction(
            new ControllerActionDescriptor { ControllerName = controller, ActionName = action }));

    [Theory]
    [InlineData("GetSubtitle", false)]
    [InlineData("GetSubtitleWithTicks", false)]
    [InlineData("GetSubtitle", true)]
    [InlineData("GetSubtitleWithTicks", true)]
    public void SubtitleGuardUsesTheEffectiveItemId(string actionName, bool queryOverride)
    {
        var routeId = Guid.NewGuid();
        var queryId = Guid.NewGuid();
        var arguments = new Dictionary<string, object?>
        {
            ["routeItemId"] = routeId,
            ["itemId"] = queryOverride ? queryId : null
        };
        var action = new ControllerActionDescriptor { ControllerName = "Subtitle", ActionName = actionName };

        Assert.True(PlaybackProbeActionFilter.TryGetTargetItemId(arguments, action, out var selected));
        Assert.Equal(queryOverride ? queryId : routeId, selected);
    }

    [Fact]
    public async Task AdaptiveSyncReplacesLegacyExternalUrlWithUnavailableEndpoint()
    {
        const string remoteItemId = "af4f63fa7397c7a484f34706be604a27";
        const string remoteLibraryId = "11111111111111111111111111111111";
        var root = Path.Combine(Path.GetTempPath(), "j2j-adaptive", Guid.NewGuid().ToString("N"));
        var instance = new SourceInstance
        {
            Id = "remote",
            BasePath = root,
            PlaybackMode = "RemoteAdaptive",
            Libraries = [new LibraryMapping { FolderName = "Movies", RemoteLibraryId = remoteLibraryId }]
        };
        var configuration = new PluginConfiguration { Instances = [instance] };
        var mirror = Path.Combine(root, "Movies");
        var legacyPath = Path.Combine(mirror, "A Movie", "A Movie.strm");
        Directory.CreateDirectory(Path.GetDirectoryName(legacyPath)!);
        try
        {
            await File.WriteAllTextAsync(legacyPath, "https://legacy.test/original");
            var store = new RemoteItemMappingStore();
            var resolver = new RemoteItemResolver(store);
            Assert.True(RemoteItemResolver.IsAdaptiveMirror(legacyPath, configuration));
            Assert.False(RemoteItemResolver.IsAdaptiveMirror(Path.ChangeExtension(legacyPath, ".mkv"), configuration));
            Assert.False(RemoteItemResolver.IsAdaptiveMirror(
                Path.Combine(root, "Movies2", "movie.strm"), configuration));
            Assert.Equal(RemoteItemResolutionStatus.Rejected, (await resolver.ResolveAsync(legacyPath, configuration)).Status);

            using var client = new RemoteJellyfinClient("https://remote.test", "user", "password");
            var generator = new MirrorGenerator(client, instance.Id, "http://local-jellyfin.test:8096", false, false,
                NullLogger.Instance, instance.PlaybackMode, remoteLibraryId: remoteLibraryId);
            await generator.GenerateAsync(
                [new RemoteItem { Id = remoteItemId, Name = "A Movie", Type = "Movie" }],
                mirror, CancellationToken.None);

            Assert.Equal("http://local-jellyfin.test:8096/JellyfinToJellyfin/adaptive-unavailable",
                await File.ReadAllTextAsync(legacyPath));
            var resolution = await resolver.ResolveAsync(legacyPath, configuration);
            Assert.Equal(RemoteItemResolutionStatus.Resolved, resolution.Status);
            Assert.Equal(remoteItemId, resolution.Mapping?.RemoteItemId);

            instance.PlaybackMode = "Proxy";
            Assert.False(RemoteItemResolver.IsAdaptiveMirror(legacyPath, configuration));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
