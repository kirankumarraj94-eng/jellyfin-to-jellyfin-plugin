using System.Text.Json;
using JellyfinToJellyfin.Configuration;
using JellyfinToJellyfin.Services.Playback;
using Microsoft.AspNetCore.WebUtilities;

namespace JellyfinToJellyfin.Tests;

public sealed class RemoteWebDirectPlaybackTests
{
    internal const string RemoteItemId = "a578b6ca0c3c4e50a8ce6f6a4c4e71a1";
    internal const string RemoteSourceId = "358c817ae67343caae4ac101ec0c33b0";
    internal const string Response = """
        {
          "PlaySessionId":"remote-session",
          "MediaSources":[{
            "Id":"358c817ae67343caae4ac101ec0c33b0","Protocol":"File",
            "Name":"private-name","Path":"/remote/private.mp4","Container":"mp4",
            "Bitrate":2300000,"RunTimeTicks":1200000000,
            "SupportsDirectPlay":true,"SupportsTranscoding":true,
            "TranscodingUrl":"https://other.invalid/manifest.m3u8?ApiKey=raw-secret",
            "DefaultAudioStreamIndex":2,"DefaultSubtitleStreamIndex":5,
            "MediaStreams":[
              {"Type":"Video","Index":0,"Codec":"h264","Width":1920,"Height":1080},
              {"Type":"Audio","Index":1,"Codec":"aac","Channels":2,"IsDefault":true},
              {"Type":"Audio","Index":2,"Codec":"aac","Channels":6},
              {"Type":"Subtitle","Index":5,"Codec":"srt","Language":"eng","Path":"/private/subtitle.srt"}
            ]
          }]
        }
        """;

    internal static SourceInstance NewInstance() => new()
    {
        PlaybackMode = "RemoteAdaptive",
        BaseUrl = "https://remote-direct.test/jellyfin",
        Username = "private-account",
        Password = "fixture-password",
        AllowRemoteAccountTokenDelivery = true
    };

    internal static RemoteItemMapping Mapping => new() { RemoteItemId = RemoteItemId, MediaKind = "video" };

    [Fact]
    public void BuildsTransportAndMetadataFromAnAllowlist()
    {
        var itemId = Guid.NewGuid();
        var response = RemoteWebDirectPlayback.Build(NewInstance(), Mapping, itemId,
            Request("""{"DeviceProfile":{},"SubtitleStreamIndex":5}"""), Request(Response), "token+fixture");
        Assert.NotNull(response);
        var source = Assert.Single(response.MediaSources);
        Assert.Equal(itemId.ToString("N"), source.Id);
        Assert.Equal("mp4", source.Container);
        Assert.Equal(2300000, source.Bitrate);
        Assert.Equal(1200000000, source.RunTimeTicks);
        Assert.Equal(1920, source.MediaStreams[0].Width);
        Assert.Equal("h264", source.MediaStreams[0].Codec);
        Assert.Equal(6, source.MediaStreams[2].Channels);
        Assert.Equal(2, source.MediaStreams[2].Index);
        Assert.Equal(1, source.DefaultAudioStreamIndex);
        Assert.True(source.IsRemote && source.SupportsDirectPlay);
        Assert.False(source.SupportsProbing || source.SupportsDirectStream || source.SupportsTranscoding);
        Assert.Empty(source.RequiredHttpHeaders);
        var mediaUrl = new Uri(source.Path);
        Assert.Equal($"/jellyfin/Videos/{RemoteItemId}/stream", mediaUrl.AbsolutePath);
        var query = QueryHelpers.ParseQuery(mediaUrl.Query);
        Assert.Equal("token+fixture", query["ApiKey"].ToString());
        Assert.Equal("true", query["Static"].ToString());
        Assert.Equal(RemoteSourceId, query["MediaSourceId"].ToString());
        Assert.Equal(response.PlaySessionId, query["PlaySessionId"].ToString());
        var subtitle = source.MediaStreams[3];
        Assert.True(subtitle.IsExternalUrl);
        Assert.Equal($"/jellyfin/Videos/{RemoteItemId}/{RemoteSourceId}/Subtitles/5/Stream.vtt", new Uri(subtitle.DeliveryUrl).AbsolutePath);
        var json = JsonSerializer.Serialize(response);
        foreach (var secret in new[] { "private-name", "/private/", "private-account", "fixture-password", "remote-session", "raw-secret", "other.invalid" })
        {
            Assert.DoesNotContain(secret, json, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"DeviceProfile\":{},\"EnableDirectPlay\":false}")]
    [InlineData("{\"DeviceProfile\":{},\"AudioStreamIndex\":2}")]
    [InlineData("{\"DeviceProfile\":{},\"SubtitleStreamIndex\":22}")]
    [InlineData("{\"DeviceProfile\":{},\"AlwaysBurnInSubtitleWhenTranscoding\":true}")]
    public void UnsupportedSelectionsFailClosed(string preferences)
        => Assert.Null(RemoteWebDirectPlayback.Build(NewInstance(), Mapping, Guid.NewGuid(),
            Request(preferences), Request(Response), "token"));

    [Fact]
    public void RemuxAndHlsOnlySourcesNeverBecomeExternalPaths()
        => Assert.Null(RemoteWebDirectPlayback.Build(NewInstance(), Mapping, Guid.NewGuid(),
            Request("""{"DeviceProfile":{}}"""),
            Request(Response.Replace("\"SupportsDirectPlay\":true", "\"SupportsDirectPlay\":false", StringComparison.Ordinal)), "token"));

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void DisabledDeliveryNeverReturnsToken(bool optIn, bool enabled)
    {
        var instance = NewInstance();
        instance.AllowRemoteAccountTokenDelivery = optIn;
        instance.Enabled = enabled;
        Assert.Null(RemoteWebDirectPlayback.Build(instance, Mapping, Guid.NewGuid(),
            Request("""{"DeviceProfile":{}}"""), Request(Response), "token"));
    }

    [Fact]
    public void OldConfigurationsDefaultOff()
    {
        var instance = JsonSerializer.Deserialize<SourceInstance>("""{"PlaybackMode":"RemoteAdaptive"}""")!;
        Assert.False(instance.AllowRemoteAccountTokenDelivery);
        Assert.True(JsonSerializer.Deserialize<SourceInstance>(JsonSerializer.Serialize(NewInstance()))!.AllowRemoteAccountTokenDelivery);
    }

    [Fact]
    public async Task ConcurrentLocalSessionsHaveDistinctReportingIds()
    {
        var instance = NewInstance();
        var localItemId = Guid.NewGuid();
        var request = Request("""{"DeviceProfile":{}}""");
        var remoteResponse = Request(Response);
        var sessions = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
            RemoteWebDirectPlayback.Build(instance, Mapping, localItemId, request, remoteResponse, "shared-fixture-token")!)));
        Assert.Equal(sessions.Length, sessions.Select(session => session.PlaySessionId).Distinct().Count());
        Assert.All(sessions, session => Assert.Equal(localItemId.ToString("N"), Assert.Single(session.MediaSources).Id));
    }

    internal static JsonElement Request(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
