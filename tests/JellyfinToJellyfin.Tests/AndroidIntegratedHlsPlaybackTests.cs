using System.Text.Json;
using JellyfinToJellyfin.Services.Playback;
using JellyfinToJellyfin.Services.Remote;
using Microsoft.AspNetCore.WebUtilities;

namespace JellyfinToJellyfin.Tests;

public sealed class AndroidIntegratedHlsPlaybackTests
{
    private const string Item = RemoteWebDirectPlaybackTests.RemoteItemId;
    private const string Source = RemoteWebDirectPlaybackTests.RemoteSourceId;
    private const string Session = "11111111111111111111111111111111";
    private const string Token = "fixture-token";

    private static JsonElement Parsed(string json) => RemoteWebDirectPlaybackTests.Request(json);

    private static JsonElement Request(string name = "Jellyfin for Android")
        => Parsed(JsonSerializer.Serialize(new { DeviceProfile = new { Name = name } }));

    private static JsonElement RemoteResponse()
    {
        var manifest = $"/Videos/{Item}/master.m3u8?DeviceId={RemoteJellyfinClient.DeviceId}&MediaSourceId={Source}&PlaySessionId={Session}&ApiKey={Token}";
        return Parsed(JsonSerializer.Serialize(new
        {
            PlaySessionId = Session,
            MediaSources = new[]
            {
                new
                {
                    Id = Source,
                    Protocol = "File",
                    SupportsDirectPlay = true,
                    SupportsTranscoding = true,
                    TranscodingSubProtocol = "hls",
                    TranscodingUrl = manifest,
                    Container = "mp4",
                    RunTimeTicks = 12345,
                }
            }
        }));
    }

    [Fact]
    public void AndroidIntegratedReceivesRealRemoteHlsManifest()
    {
        var instance = RemoteWebDirectPlaybackTests.NewInstance();
        instance.EnableRemoteHls = true;
        var localItemId = Guid.NewGuid();
        var result = AndroidIntegratedHlsPlayback.Build(instance,
            RemoteWebDirectPlaybackTests.Mapping, localItemId, Request(), RemoteResponse(), Token);

        Assert.NotNull(result);
        var source = Assert.Single(result.MediaSources);
        Assert.Equal(localItemId.ToString("N"), source.Id);
        Assert.Equal("m3u8", source.Container);
        Assert.True(source.SupportsDirectPlay);
        Assert.False(source.SupportsTranscoding || source.SupportsDirectStream || source.SupportsProbing);
        Assert.Null(source.TranscodingUrl);
        Assert.NotNull(source.Path);
        var uri = new Uri(source.Path);
        Assert.Equal("https", uri.Scheme);
        Assert.Equal("remote-direct.test", uri.Host);
        Assert.EndsWith($"/Videos/{Item}/master.m3u8", uri.AbsolutePath, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(Token, QueryHelpers.ParseQuery(uri.Query)["ApiKey"].ToString());
    }

    [Fact]
    public void BrowserAndNonAndroidProfilesAreUnaffected()
    {
        var instance = RemoteWebDirectPlaybackTests.NewInstance();
        instance.EnableRemoteHls = true;
        Assert.Null(AndroidIntegratedHlsPlayback.Build(instance,
            RemoteWebDirectPlaybackTests.Mapping, Guid.NewGuid(),
            Request("Jellyfin Web"), RemoteResponse(), Token));
        Assert.Null(AndroidIntegratedHlsPlayback.Build(instance,
            RemoteWebDirectPlaybackTests.Mapping, Guid.NewGuid(),
            Parsed("""{"DeviceProfile":{}}"""), RemoteResponse(), Token));
    }

    [Fact]
    public void OptInAndVerifiedRemoteHlsAreMandatory()
    {
        var instance = RemoteWebDirectPlaybackTests.NewInstance();
        instance.EnableRemoteHls = false;
        Assert.Null(AndroidIntegratedHlsPlayback.Build(instance, RemoteWebDirectPlaybackTests.Mapping,
            Guid.NewGuid(), Request(), RemoteResponse(), Token));
        instance.EnableRemoteHls = true;
        instance.AllowRemoteAccountTokenDelivery = false;
        Assert.Null(AndroidIntegratedHlsPlayback.Build(instance, RemoteWebDirectPlaybackTests.Mapping,
            Guid.NewGuid(), Request(), RemoteResponse(), Token));
        instance.AllowRemoteAccountTokenDelivery = true;
        Assert.Null(AndroidIntegratedHlsPlayback.Build(instance, RemoteWebDirectPlaybackTests.Mapping,
            Guid.NewGuid(), Request(), RemoteResponse(), null));
        Assert.Null(AndroidIntegratedHlsPlayback.Build(instance, RemoteWebDirectPlaybackTests.Mapping,
            Guid.NewGuid(), Request(), RemoteResponse(), "wrong-token"));
        Assert.Null(AndroidIntegratedHlsPlayback.Build(instance, RemoteWebDirectPlaybackTests.Mapping,
            Guid.NewGuid(), Parsed("""{"DeviceProfile":{"Name":"Jellyfin for Android"},"EnableDirectPlay":false}"""),
            RemoteResponse(), Token));
    }
}
