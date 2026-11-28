using System.Collections.Concurrent;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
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

    [Fact]
    public void PreservesSelectedAudioAndStockCodecOptions()
    {
        var delivery = Create(ValidUrl + "&AudioStreamIndex=2&mpeg4-profile=simpleprofile",
            request: """{"DeviceProfile":{},"AudioStreamIndex":2}""");
        Assert.NotNull(delivery);
        Assert.Equal(2, delivery.Source.DefaultAudioStreamIndex);
        Assert.Contains("mpeg4-profile=simpleprofile", delivery.Url, StringComparison.Ordinal);
        Assert.Null(Create(ValidUrl + "&AudioStreamIndex=1",
            request: """{"DeviceProfile":{},"AudioStreamIndex":2}"""));
    }

    [Fact]
    public async Task ConcurrentSessionsCannotStopOrReplayAnotherOwnersEncoding()
    {
        var stopped = new ConcurrentBag<RemoteHlsDelivery>();
        using var sessions = new RemoteHlsSessions(TimeProvider.System, (delivery, _) =>
        {
            stopped.Add(delivery);
            return Task.CompletedTask;
        });
        var owner = Guid.NewGuid();
        var otherOwner = Guid.NewGuid();
        var item = Guid.NewGuid();
        var template = Create(ValidUrl)!;
        var plans = Enumerable.Range(0, 3).Select(index => template with
        {
            BaseUrl = $"https://remote-{index}.test",
            RemoteSessionId = Guid.NewGuid().ToString("N")
        }).ToArray();
        var entries = await Task.WhenAll(plans.Select((plan, index) => Task.Run(() =>
            sessions.Create(index < 2 ? owner : otherOwner, item, $"source-{index}", plan)!)));
        Assert.Equal(3, entries.Select(entry => entry.Cookie).Distinct().Count());
        Assert.All(entries, entry => Assert.True(sessions.Activate(entry)));
        Assert.Null(sessions.Find(entries[0].Id, entries[1].Cookie));
        Assert.Null(sessions.Find(entries[0].Id, entries[2].Cookie));
        await sessions.StopAsync(entries[0].Id, otherOwner, item);
        await sessions.StopAsync(entries[0].Id, owner, Guid.NewGuid());
        Assert.Empty(stopped);
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => sessions.StopAsync(entries[0].Id, owner, item)));
        Assert.Same(plans[0], Assert.Single(stopped));
        Assert.Null(sessions.Find(entries[0].Id, entries[0].Cookie));
        Assert.NotNull(sessions.Find(entries[1].Id, entries[1].Cookie));
        Assert.NotNull(sessions.Find(entries[2].Id, entries[2].Cookie));
    }

    [Fact]
    public void RedirectCookiesExpireBeforeAndAfterActivation()
    {
        var clock = new FixtureClock();
        using var sessions = new RemoteHlsSessions(clock, (_, _) => Task.CompletedTask);
        var idle = sessions.Create(Guid.NewGuid(), Guid.NewGuid(), "source", Create(ValidUrl)!)!;
        var active = sessions.Create(Guid.NewGuid(), Guid.NewGuid(), "source", Create(ValidUrl)!)!;
        Assert.True(sessions.Activate(active));
        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Null(sessions.Find(idle.Id, idle.Cookie));
        Assert.False(sessions.Activate(idle));
        Assert.NotNull(sessions.Find(active.Id, active.Cookie));
        clock.Advance(TimeSpan.FromHours(8));
        Assert.Null(sessions.Find(active.Id, active.Cookie));
    }

    [Theory]
    [InlineData(204)]
    [InlineData(404)]
    [InlineData(503)]
    public async Task CleanupRunsAfterAnyNativeStopResultWithoutReplacingIt(int status)
    {
        var action = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor());
        var response = new StatusCodeResult(status);
        var result = new ActionExecutedContext(action, new List<IFilterMetadata>(), new object()) { Result = response };
        var nativeRan = false;
        var cleaned = false;
        await PlaybackProbeActionFilter.ExecuteNativeStopAsync(() =>
        {
            nativeRan = true;
            return Task.FromResult(result);
        }, () =>
        {
            Assert.True(nativeRan);
            cleaned = true;
            return Task.CompletedTask;
        });
        Assert.True(cleaned);
        Assert.Same(response, result.Result);
    }

    private sealed class FixtureClock : TimeProvider
    {
        private DateTimeOffset _now = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan duration) => _now += duration;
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
