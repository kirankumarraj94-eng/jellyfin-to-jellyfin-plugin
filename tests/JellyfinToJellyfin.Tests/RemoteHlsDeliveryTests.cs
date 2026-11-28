using System.Text.Json;
using Jellyfin.Data.Enums;
using JellyfinToJellyfin.Services.Playback;
using JellyfinToJellyfin.Services.Remote;
using Microsoft.AspNetCore.WebUtilities;

namespace JellyfinToJellyfin.Tests;

public sealed class RemoteHlsDeliveryTests
{
    private const string Session = "11111111111111111111111111111111";
    private const string Item = RemoteWebDirectPlaybackTests.RemoteItemId;
    private const string Source = RemoteWebDirectPlaybackTests.RemoteSourceId;
    private const string Token = "fixture-token";
    private static string ValidUrl =>
        $"/videos/{Item}/master.m3u8?DeviceId={RemoteJellyfinClient.DeviceId}&MediaSourceId={Source}&PlaySessionId={Session}&ApiKey={Token}&VideoBitrate=240000&SegmentContainer=mp4";

    [Fact]
    public void AcceptsOnlyNegotiatedHlsAndPreservesRemoteEncodingParameters()
    {
        var delivery = Create(ValidUrl);
        Assert.NotNull(delivery);
        Assert.Equal(Session, delivery.RemoteSessionId);
        Assert.Equal(RemoteJellyfinClient.DeviceId, delivery.DeviceId);
        Assert.Equal(MediaStreamProtocol.hls, delivery.Source.TranscodingSubProtocol);
        Assert.True(delivery.Source.SupportsTranscoding);
        Assert.False(delivery.Source.SupportsDirectPlay || delivery.Source.SupportsDirectStream || delivery.Source.SupportsProbing);
        Assert.Null(delivery.Source.Path);
        Assert.Null(delivery.Source.TranscodingUrl);

        var uri = new Uri(delivery.Url);
        Assert.Equal("remote-direct.test", uri.Host);
        Assert.Equal($"/jellyfin/videos/{Item}/master.m3u8", uri.AbsolutePath);
        var query = QueryHelpers.ParseQuery(uri.Query);
        Assert.Equal("240000", query["VideoBitrate"].ToString());
        Assert.Equal("mp4", query["SegmentContainer"].ToString());
        Assert.Equal(Token, query["ApiKey"].ToString());
    }

    [Fact]
    public void AcceptsJellyfinGuidFormattingInTheManifestRoute()
    {
        var dashed = Guid.Parse(Item).ToString("D");
        Assert.NotNull(Create(ValidUrl.Replace($"/{Item}/", $"/{dashed}/", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("absolute")]
    [InlineData("scheme-relative")]
    [InlineData("traversal")]
    [InlineData("wrong-item")]
    [InlineData("wrong-token")]
    [InlineData("duplicate-token")]
    [InlineData("wrong-session")]
    [InlineData("wrong-device")]
    [InlineData("url-valued-query")]
    public void RejectsUnsafeOrUnrelatedRemoteDestinations(string mutation)
    {
        var url = mutation switch
        {
            "absolute" => "https://elsewhere.invalid" + ValidUrl,
            "scheme-relative" => "//elsewhere.invalid" + ValidUrl,
            "traversal" => "/../" + ValidUrl,
            "wrong-item" => ValidUrl.Replace(Item, Session, StringComparison.Ordinal),
            "wrong-token" => ValidUrl.Replace(Token, "bad-token", StringComparison.Ordinal),
            "duplicate-token" => ValidUrl + "&ApiKey=other",
            "wrong-session" => ValidUrl.Replace(Session, Source, StringComparison.Ordinal),
            "wrong-device" => ValidUrl.Replace(RemoteJellyfinClient.DeviceId, "other-device", StringComparison.Ordinal),
            "url-valued-query" => ValidUrl + "&VideoCodec=https%3A%2F%2Felsewhere.invalid",
            _ => throw new ArgumentException(nameof(mutation))
        };
        Assert.Null(Create(url));
    }

    [Fact]
    public void RequiresHlsOptInAndHonorsDisabledTranscoding()
    {
        Assert.False(new JellyfinToJellyfin.Configuration.SourceInstance().EnableRemoteHls);
        Assert.Null(Create(ValidUrl, enabled: false));
        Assert.Null(Create(ValidUrl, request: """{"DeviceProfile":{},"EnableTranscoding":false}"""));
        Assert.Null(Create(ValidUrl, request: """{"DeviceProfile":{},"SubtitleStreamIndex":2}"""));
        Assert.NotNull(Create(ValidUrl + "&SubtitleStreamIndex=2&SubtitleMethod=Encode",
            request: """{"DeviceProfile":{},"SubtitleStreamIndex":2}"""));
    }

    [Fact]
    public async Task KeepsRedirectCredentialsAndCleanupScopedToTheOwningSession()
    {
        using var sessions = new RemoteHlsSessions();
        var user = Guid.NewGuid();
        var item = Guid.NewGuid();
        var entry = sessions.Create(user, item, "fixture", Create(ValidUrl)!);
        Assert.NotNull(entry);
        Assert.Null(sessions.Find(entry.Id, null));
        Assert.Null(sessions.Find(entry.Id, new string('0', 64)));
        Assert.Same(entry, sessions.Find(entry.Id, entry.Cookie));
        await sessions.StopAsync(entry.Id, Guid.NewGuid(), item);
        await sessions.StopAsync(entry.Id, user, Guid.NewGuid());
        Assert.Same(entry, sessions.Find(entry.Id, entry.Cookie));
        await sessions.StopAsync(entry.Id, user, item);
        Assert.Null(sessions.Find(entry.Id, entry.Cookie));
    }

    private static RemoteHlsDelivery? Create(string url, bool enabled = true, string request = """{"DeviceProfile":{}}""")
    {
        var instance = RemoteWebDirectPlaybackTests.NewInstance();
        instance.EnableRemoteHls = enabled;
        var response = JsonSerializer.SerializeToElement(new
        {
            PlaySessionId = Session,
            MediaSources = new[]
            {
                new { Id = Source, Protocol = "File", SupportsTranscoding = true, SupportsDirectStream = false, TranscodingSubProtocol = "hls", TranscodingUrl = url }
            }
        });
        return RemoteHlsDelivery.Create(instance, RemoteWebDirectPlaybackTests.Mapping,
            RemoteWebDirectPlaybackTests.Request(request), response, Token);
    }
}
