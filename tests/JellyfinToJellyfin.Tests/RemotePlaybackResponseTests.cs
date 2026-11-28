using System.Text.Json;
using JellyfinToJellyfin.Services.Playback;
using Xunit;

namespace JellyfinToJellyfin.Tests;

public sealed class RemotePlaybackResponseTests
{
    private static RemotePlaybackResponse Parse(string json)
    {
        using var document = JsonDocument.Parse(json);

        return RemotePlaybackResponseParser.Parse(
            document.RootElement);
    }

    [Fact]
    public void ParsesDirectPlayResponse()
    {
        var response = Parse("""
        {
            "PlaySessionId": "session1",
            "MediaSources": [{
                "Id": "source1",
                "Container": "mp4",
                "Bitrate": 8000000,
                "SupportsDirectPlay": true
            }]
        }
        """);

        Assert.True(response.IsSuccessful);
        Assert.Equal("session1", response.PlaySessionId);

        var source = Assert.Single(response.MediaSources);

        Assert.Equal("source1", source.Id);
        Assert.Equal("mp4", source.Container);
        Assert.Equal(8000000L, source.Bitrate);
        Assert.True(source.CanPlay);
    }

    [Fact]
    public void ParsesRemoteHlsCapabilities()
    {
        var response = Parse("""
        {
            "MediaSources": [{
                "Id": "source1",
                "Container": "mkv",
                "SupportsTranscoding": true,
                "TranscodingContainer": "ts",
                "TranscodingSubProtocol": "hls",
                "TranscodingUrl": "/videos/test/master.m3u8"
            }]
        }
        """);

        var source = Assert.Single(response.MediaSources);

        Assert.True(source.SupportsTranscoding);
        Assert.True(source.HasTranscodingUrl);
        Assert.Equal("ts", source.TranscodingContainer);
        Assert.Equal("hls", source.TranscodingSubProtocol);
    }

    [Fact]
    public void AcceptsCamelCaseResponse()
    {
        var response = Parse("""
        {
            "playSessionId": "session1",
            "mediaSources": [{
                "id": "source1",
                "supportsDirectPlay": true
            }]
        }
        """);

        Assert.True(response.IsSuccessful);
        Assert.Equal("session1", response.PlaySessionId);
    }

    [Fact]
    public void DoesNotExposeSensitiveRemoteProperties()
    {
        var response = Parse("""
        {
            "MediaSources": [{
                "Id": "source1",
                "Path": "/private/movies/movie.mkv",
                "RequiredHttpHeaders": {
                    "Authorization": "private-token"
                },
                "SupportsTranscoding": true,
                "TranscodingUrl":
                    "/videos/test/master.m3u8?api_key=private-token"
            }]
        }
        """);

        var serialized = JsonSerializer.Serialize(response);

        Assert.DoesNotContain("private-token", serialized);
        Assert.DoesNotContain("/private/movies", serialized);
        Assert.DoesNotContain("api_key", serialized);
    }

    [Fact]
    public void RecognizesRemotePlaybackError()
    {
        var response = Parse("""
        {
            "ErrorCode": "NoCompatibleStream",
            "MediaSources": []
        }
        """);

        Assert.False(response.IsSuccessful);
        Assert.Equal("NoCompatibleStream", response.ErrorCode);
    }

    [Fact]
    public void EmptyMediaSourcesAreUnavailable()
    {
        Assert.False(Parse("""
        {"MediaSources":[]}
        """).IsSuccessful);
    }

    [Fact]
    public void MissingMediaSourcesAreUnavailable()
    {
        Assert.False(Parse("{}").IsSuccessful);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("true")]
    public void RejectsNonObjectResponses(string json)
    {
        Assert.Throws<ArgumentException>(() => Parse(json));
    }

    [Theory]
    [InlineData("{\"MediaSources\":[{}]}")]
    [InlineData("{\"MediaSources\":[{\"Id\":\"\"}]}")]
    [InlineData("{\"MediaSources\":[null]}")]
    public void RejectsInvalidMediaSource(string json)
    {
        Assert.Throws<JsonException>(() => Parse(json));
    }

    [Fact]
    public void RejectsDuplicateMediaSources()
    {
        Assert.Throws<JsonException>(() => Parse("""
        {
            "MediaSources": [
                {"Id":"source1"},
                {"Id":"SOURCE1"}
            ]
        }
        """));
    }

    [Fact]
    public void RejectsNegativeBitrate()
    {
        Assert.Throws<JsonException>(() => Parse("""
        {
            "MediaSources": [{
                "Id":"source1",
                "Bitrate":-1
            }]
        }
        """));
    }

    [Fact]
    public void PrefersDirectPlay()
    {
        var response = Parse("""
        {
            "MediaSources": [{
                "Id":"source1",
                "SupportsDirectPlay":true,
                "SupportsDirectStream":true,
                "SupportsTranscoding":true,
                "TranscodingUrl":"/test/master.m3u8"
            }]
        }
        """);

        Assert.Equal(
            RemotePlaybackMethod.DirectPlay,
            RemotePlaybackSelector.Select(response).Method);
    }

    [Fact]
    public void SelectsDirectStreamWhenDirectPlayUnavailable()
    {
        var response = Parse("""
        {
            "MediaSources": [{
                "Id":"source1",
                "SupportsDirectStream":true,
                "SupportsTranscoding":true,
                "TranscodingUrl":"/test/master.m3u8"
            }]
        }
        """);

        Assert.Equal(
            RemotePlaybackMethod.DirectStream,
            RemotePlaybackSelector.Select(response).Method);
    }

    [Fact]
    public void SelectsRemoteTranscoding()
    {
        var response = Parse("""
        {
            "MediaSources": [{
                "Id":"source1",
                "SupportsTranscoding":true,
                "TranscodingUrl":"/test/master.m3u8"
            }]
        }
        """);

        Assert.Equal(
            RemotePlaybackMethod.Transcode,
            RemotePlaybackSelector.Select(response).Method);
    }

    [Fact]
    public void TranscodingRequiresAvailableUrl()
    {
        var response = Parse("""
        {
            "MediaSources": [{
                "Id":"source1",
                "SupportsTranscoding":true
            }]
        }
        """);

        Assert.Equal(
            RemotePlaybackMethod.Unavailable,
            RemotePlaybackSelector.Select(response).Method);
    }

    [Fact]
    public void RespectsDisabledTranscoding()
    {
        var response = Parse("""
        {
            "MediaSources": [{
                "Id":"source1",
                "SupportsTranscoding":true,
                "TranscodingUrl":"/test/master.m3u8"
            }]
        }
        """);

        Assert.Equal(
            RemotePlaybackMethod.Unavailable,
            RemotePlaybackSelector.Select(
                response,
                allowTranscoding:false).Method);
    }

    [Fact]
    public void RespectsDisabledDirectPlay()
    {
        var response = Parse("""
        {
            "MediaSources": [{
                "Id":"source1",
                "SupportsDirectPlay":true,
                "SupportsTranscoding":true,
                "TranscodingUrl":"/test/master.m3u8"
            }]
        }
        """);

        Assert.Equal(
            RemotePlaybackMethod.Transcode,
            RemotePlaybackSelector.Select(
                response,
                allowDirectPlay:false).Method);
    }

    [Fact]
    public void SelectsCompatibleAlternativeMediaSource()
    {
        var response = Parse("""
        {
            "MediaSources": [
                {"Id":"source1"},
                {
                    "Id":"source2",
                    "SupportsDirectPlay":true
                }
            ]
        }
        """);

        var selection =
            RemotePlaybackSelector.Select(response);

        Assert.Equal(
            RemotePlaybackMethod.DirectPlay,
            selection.Method);

        Assert.Equal("source2", selection.Source?.Id);
    }

    [Fact]
    public void RemoteErrorPreventsPlaybackSelection()
    {
        var response = Parse("""
        {
            "ErrorCode":"NoCompatibleStream",
            "MediaSources":[{
                "Id":"source1",
                "SupportsDirectPlay":true
            }]
        }
        """);

        Assert.Equal(
            RemotePlaybackMethod.Unavailable,
            RemotePlaybackSelector.Select(response).Method);
    }

    [Fact]
    public void RespectsDisabledDirectStream()
    {
        var response = Parse("""
        {
            "MediaSources":[{
                "Id":"source1",
                "SupportsDirectStream":true,
                "SupportsTranscoding":true,
                "TranscodingUrl":"/test/master.m3u8"
            }]
        }
        """);

        Assert.Equal(
            RemotePlaybackMethod.Transcode,
            RemotePlaybackSelector.Select(
                response,
                allowDirectStream:false).Method);
    }
}
