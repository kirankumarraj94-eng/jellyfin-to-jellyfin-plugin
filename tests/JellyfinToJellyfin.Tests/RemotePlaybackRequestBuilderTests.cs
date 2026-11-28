using System.Text.Json;
using JellyfinToJellyfin.Services.Playback;
using Xunit;

namespace JellyfinToJellyfin.Tests;

public sealed class RemotePlaybackRequestBuilderTests
{
    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static JsonElement Build(string json)
    {
        return RemotePlaybackRequestBuilder.Build(
            Parse(json));
    }

    [Fact]
    public void PreservesPlaybackRequirements()
    {
        var result = Build("""
        {
            "MaxStreamingBitrate": 2000000,
            "StartTimeTicks": 120000000,
            "AudioStreamIndex": 2,
            "SubtitleStreamIndex": 11,
            "MaxAudioChannels": 2,
            "EnableDirectPlay": true,
            "EnableDirectStream": false,
            "EnableTranscoding": true,
            "AllowVideoStreamCopy": false,
            "AllowAudioStreamCopy": true,
            "AlwaysBurnInSubtitleWhenTranscoding": false
        }
        """);

        Assert.Equal(2000000,
            result.GetProperty("MaxStreamingBitrate").GetInt32());

        Assert.Equal(120000000L,
            result.GetProperty("StartTimeTicks").GetInt64());

        Assert.Equal(2,
            result.GetProperty("AudioStreamIndex").GetInt32());

        Assert.Equal(11,
            result.GetProperty("SubtitleStreamIndex").GetInt32());

        Assert.Equal(2,
            result.GetProperty("MaxAudioChannels").GetInt32());

        Assert.True(
            result.GetProperty("EnableDirectPlay").GetBoolean());

        Assert.False(
            result.GetProperty("EnableDirectStream").GetBoolean());

        Assert.True(
            result.GetProperty("EnableTranscoding").GetBoolean());

        Assert.False(
            result.GetProperty("AllowVideoStreamCopy").GetBoolean());

        Assert.True(
            result.GetProperty("AllowAudioStreamCopy").GetBoolean());

        Assert.False(
            result.GetProperty(
                "AlwaysBurnInSubtitleWhenTranscoding").GetBoolean());
    }

    [Fact]
    public void PreservesDeviceProfile()
    {
        var result = Build("""
        {
            "DeviceProfile": {
                "Name": "TestClient",
                "MaxStreamingBitrate": 8000000,
                "DirectPlayProfiles": [
                    {
                        "Container": "mp4",
                        "VideoCodec": "h264",
                        "AudioCodec": "aac",
                        "Type": "Video"
                    }
                ]
            }
        }
        """);

        var profile = result.GetProperty("DeviceProfile");

        Assert.Equal("TestClient",
            profile.GetProperty("Name").GetString());

        Assert.Equal(8000000,
            profile.GetProperty("MaxStreamingBitrate").GetInt32());

        Assert.Equal("mp4",
            profile.GetProperty("DirectPlayProfiles")[0]
                .GetProperty("Container").GetString());
    }

    [Fact]
    public void RemovesLocalIdentifiersAndCredentials()
    {
        var result = Build("""
        {
            "UserId": "local-user",
            "ItemId": "local-item",
            "MediaSourceId": "local-source",
            "LiveStreamId": "local-live",
            "PlaySessionId": "local-session",
            "AccessToken": "local-token",
            "ApiKey": "local-key",
            "Password": "local-password",
            "UnknownProperty": "ignored"
        }
        """);

        Assert.Single(result.EnumerateObject());

        Assert.False(
            result.GetProperty("AutoOpenLiveStream").GetBoolean());
    }

    [Fact]
    public void ReplacesLocalUserWithRemoteUser()
    {
        var remoteUserId = Guid.NewGuid();

        var result = RemotePlaybackRequestBuilder.Build(
            Parse("""
            {
                "UserId": "local-user"
            }
            """),
            remoteUserId);

        Assert.Equal(remoteUserId.ToString("N"),
            result.GetProperty("UserId").GetString());
    }

    [Fact]
    public void OmitsUserIdWhenRemoteIdentityIsNotProvided()
    {
        var result = Build("""
        {
            "UserId": "local-user"
        }
        """);

        Assert.False(result.TryGetProperty("UserId", out _));
    }

    [Fact]
    public void AcceptsCamelCaseInput()
    {
        var result = Build("""
        {
            "maxStreamingBitrate": 4000000,
            "enableTranscoding": true
        }
        """);

        Assert.Equal(4000000,
            result.GetProperty("MaxStreamingBitrate").GetInt32());

        Assert.True(
            result.GetProperty("EnableTranscoding").GetBoolean());
    }

    [Fact]
    public void OmitsNullProperties()
    {
        var result = Build("""
        {
            "DeviceProfile": null,
            "MaxStreamingBitrate": null,
            "EnableTranscoding": null
        }
        """);

        Assert.Single(result.EnumerateObject());
    }

    [Fact]
    public void DisablesAutomaticLiveStreamOpening()
    {
        var result = Build("""
        {
            "AutoOpenLiveStream": true
        }
        """);

        Assert.False(
            result.GetProperty("AutoOpenLiveStream").GetBoolean());
    }

    [Fact]
    public void PreservesDisabledSubtitles()
    {
        var result = Build("""
        {
            "SubtitleStreamIndex": -1
        }
        """);

        Assert.Equal(-1,
            result.GetProperty("SubtitleStreamIndex").GetInt32());
    }

    [Fact]
    public void PreservesZeroStartTime()
    {
        var result = Build("""
        {
            "StartTimeTicks": 0
        }
        """);

        Assert.Equal(0L,
            result.GetProperty("StartTimeTicks").GetInt64());
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("\"invalid\"")]
    public void RejectsNonObjectRequests(string json)
    {
        Assert.Throws<ArgumentException>(() => Build(json));
    }

    [Theory]
    [InlineData("{\"MaxStreamingBitrate\":-1}")]
    [InlineData("{\"MaxStreamingBitrate\":0}")]
    [InlineData("{\"MaxStreamingBitrate\":\"2000000\"}")]
    [InlineData("{\"StartTimeTicks\":-1}")]
    [InlineData("{\"AudioStreamIndex\":-2}")]
    [InlineData("{\"SubtitleStreamIndex\":-2}")]
    [InlineData("{\"MaxAudioChannels\":0}")]
    [InlineData("{\"EnableTranscoding\":\"true\"}")]
    [InlineData("{\"DeviceProfile\":[]}")]
    public void RejectsInvalidPlaybackRequirements(string json)
    {
        Assert.Throws<ArgumentException>(() => Build(json));
    }

    [Fact]
    public void RejectsDuplicateProperties()
    {
        Assert.Throws<ArgumentException>(() => Build("""
        {
            "MaxStreamingBitrate": 2000000,
            "maxStreamingBitrate": 4000000
        }
        """));
    }

    [Fact]
    public void RejectsEmptyRemoteUserId()
    {
        Assert.Throws<ArgumentException>(() =>
            RemotePlaybackRequestBuilder.Build(
                Parse("{}"), Guid.Empty));
    }
}
