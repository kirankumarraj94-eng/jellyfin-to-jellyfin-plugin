using System.Net;
using System.Text;
using System.Text.Json;
using JellyfinToJellyfin.Configuration;
using JellyfinToJellyfin.Services.Playback;
using JellyfinToJellyfin.Services.Remote;

namespace JellyfinToJellyfin.Tests;

/// <summary>
/// Covers the user-login authentication of <see cref="RemoteJellyfinClient"/>: session token caching,
/// refresh after a 401, library discovery through /UserViews and failure reporting. No real network is used.
/// </summary>
public sealed class RemoteJellyfinClientTests
{
    [Fact]
    public async Task LogsInOnceAndReusesTheSessionToken()
    {
        using var handler = new FakeHandler()
            .EnqueueLogin("token-1")
            .EnqueueJson("""{"ServerName":"Remote Jellyfin fixture","Version":"10.11.6"}""")
            .EnqueueJson("""{"ServerName":"Remote Jellyfin fixture","Version":"10.11.6"}""");

        using var client = new RemoteJellyfinClient("http://login-once.test", "mirror", "s3cret", handler);
        await client.GetServerInfoAsync(CancellationToken.None);
        await client.GetServerInfoAsync(CancellationToken.None);

        Assert.True(client.HasCredentials);
        Assert.Equal(3, handler.Requests.Count);

        var login = handler.Requests[0];
        Assert.Equal("POST", login.Method);
        Assert.Equal("/Users/AuthenticateByName", login.Path);
        Assert.Null(login.Token);
        Assert.Contains("\"Username\":\"mirror\"", login.Body, StringComparison.Ordinal);
        Assert.Contains("\"Pw\":\"s3cret\"", login.Body, StringComparison.Ordinal);

        Assert.Equal("token-1", handler.Requests[1].Token);
        Assert.Equal("token-1", handler.Requests[2].Token);
        Assert.Equal("token-1", client.AccessToken);
    }

    [Fact]
    public async Task CredentialsNeverTravelInRequestUrls()
    {
        using var handler = new FakeHandler()
            .EnqueueLogin("token-1")
            .EnqueueJson("""{"ServerName":"Remote Jellyfin fixture"}""");

        using var client = new RemoteJellyfinClient("http://no-secrets-in-url.test", "mirror", "s3cret", handler);
        await client.GetServerInfoAsync(CancellationToken.None);

        foreach (var request in handler.Requests)
        {
            Assert.DoesNotContain("s3cret", request.Path, StringComparison.Ordinal);
            Assert.DoesNotContain("mirror", request.Path, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task LogsInAgainAndRetriesAfterUnauthorized()
    {
        using var handler = new FakeHandler()
            .EnqueueLogin("stale-token")
            .EnqueueStatus(HttpStatusCode.Unauthorized)
            .EnqueueLogin("fresh-token")
            .EnqueueJson("""{"ServerName":"Remote Jellyfin fixture"}""");

        using var client = new RemoteJellyfinClient("http://relogin-after-401.test", "mirror", "s3cret", handler);
        var info = await client.GetServerInfoAsync(CancellationToken.None);

        Assert.Equal("Remote Jellyfin fixture", info?.ServerName);
        Assert.Equal(4, handler.Requests.Count);
        Assert.Equal("stale-token", handler.Requests[1].Token);
        Assert.Equal("fresh-token", handler.Requests[3].Token);
        Assert.Equal("fresh-token", client.AccessToken);
    }

    [Fact]
    public async Task ListsLibrariesThroughUserViewsAndSkipsSpecialViews()
    {
        using var handler = new FakeHandler()
            .EnqueueLogin("token-uv")
            .EnqueueJson(
                """
                {"Items":[
                  {"Id":"movies1","Name":"Pellicules","Type":"CollectionFolder","CollectionType":"movies"},
                  {"Id":"playlists","Name":"Playlists","Type":"UserView"},
                  {"Id":"music1","Name":"Musica","Type":"CollectionFolder","CollectionType":"music"}
                ],"TotalRecordCount":3}
                """);

        using var client = new RemoteJellyfinClient("http://user-views.test", "mirror", "s3cret", handler);
        var libraries = await client.GetLibrariesAsync(CancellationToken.None);

        Assert.Equal(2, libraries.Count);
        Assert.Equal("Pellicules", libraries[0].Name);
        Assert.Equal("movies1", libraries[0].ItemId);
        Assert.Equal("movies", libraries[0].CollectionType);
        Assert.Equal("Musica", libraries[1].Name);
        Assert.StartsWith("/UserViews", handler.Requests[1].Path, StringComparison.Ordinal);
        Assert.DoesNotContain(handler.Requests, r => r.Path.StartsWith("/Library/VirtualFolders", StringComparison.Ordinal));
    }

    [Fact]
    public async Task LoginFailureReportsStatusWithoutAccountCredentials()
    {
        using var handler = new FakeHandler()
            .EnqueueStatus(HttpStatusCode.Unauthorized);

        using var client = new RemoteJellyfinClient("http://login-fails.test", "mirror", "wrong", handler);

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetServerInfoAsync(CancellationToken.None));
        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
        Assert.DoesNotContain("mirror", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("wrong", error.Message, StringComparison.Ordinal);
        Assert.Contains("HTTP 401", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AuthorizationHeaderIdentifiesThePluginWithoutSecrets()
    {
        var header = RemoteJellyfinClient.BuildAuthorizationHeader();

        Assert.StartsWith("MediaBrowser ", header, StringComparison.Ordinal);
        Assert.Contains("Client=\"Jellyfin to Jellyfin\"", header, StringComparison.Ordinal);
        Assert.Contains("DeviceId=\"j2j-", header, StringComparison.Ordinal);
        Assert.DoesNotContain("s3cret", header, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ClientWithoutCredentialsRefusesToAuthenticate()
    {
        using var handler = new FakeHandler();
        using var client = new RemoteJellyfinClient("http://no-credentials.test", string.Empty, string.Empty, handler);

        Assert.False(client.HasCredentials);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetAccessTokenAsync(CancellationToken.None));
        Assert.Contains("credentials", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task RequestsRemotePlaybackInformation()
    {
        using var handler = new FakeHandler()
            .EnqueueLogin("playback-token")
            .EnqueueJson(
                """
                {
                  "PlaySessionId": "remote-session",
                  "MediaSources": [
                    {
                      "Id": "remote-source",
                      "SupportsDirectPlay": false,
                      "SupportsTranscoding": true,
                      "TranscodingUrl": "/videos/test/master.m3u8",
                      "TranscodingContainer": "ts",
                      "TranscodingSubProtocol": "hls"
                    }
                  ]
                }
                """);

        using var client = new RemoteJellyfinClient(
            "https://playback-info.test",
            "mirror", "test-password", handler);

        using var request = System.Text.Json.JsonDocument.Parse(
            """
            {
              "MaxStreamingBitrate": 2000000,
              "EnableDirectPlay": false,
              "EnableTranscoding": true,
              "AudioStreamIndex": 2,
              "SubtitleStreamIndex": -1
            }
            """);

        var result = await client.GetPlaybackInfoAsync(
            "af4f63fa7397c7a484f34706be604a27",
            request.RootElement,
            CancellationToken.None);

        Assert.Equal(2, handler.Requests.Count);

        var sent = handler.Requests[1];

        Assert.Equal("POST", sent.Method);
        Assert.Equal(
            "/Items/af4f63fa7397c7a484f34706be604a27/PlaybackInfo",
            sent.Path);

        Assert.Equal("playback-token", sent.Token);

        using var body = System.Text.Json.JsonDocument.Parse(
            sent.Body!);

        Assert.Equal(2000000, body.RootElement
            .GetProperty("MaxStreamingBitrate").GetInt32());

        Assert.Equal(2, body.RootElement
            .GetProperty("AudioStreamIndex").GetInt32());

        Assert.Equal(-1, body.RootElement
            .GetProperty("SubtitleStreamIndex").GetInt32());

        Assert.Equal("remote-session",
            result.GetProperty("PlaySessionId").GetString());

        var source = result.GetProperty("MediaSources")[0];

        Assert.True(source.GetProperty(
            "SupportsTranscoding").GetBoolean());

        Assert.Equal("/videos/test/master.m3u8",
            source.GetProperty("TranscodingUrl").GetString());
    }

    [Fact]
    public async Task RetriesPlaybackRequestAfterUnauthorized()
    {
        using var handler = new FakeHandler()
            .EnqueueLogin("expired-playback-token")
            .EnqueueStatus(HttpStatusCode.Unauthorized)
            .EnqueueLogin("fresh-playback-token")
            .EnqueueJson(
                """
                {"PlaySessionId":"new-session","MediaSources":[]}
                """);

        using var client = new RemoteJellyfinClient(
            "https://playback-retry.test",
            "mirror", "test-password", handler);

        using var request = System.Text.Json.JsonDocument.Parse(
            """{"MaxStreamingBitrate":2000000}""");

        var result = await client.GetPlaybackInfoAsync(
            "af4f63fa7397c7a484f34706be604a27",
            request.RootElement,
            CancellationToken.None);

        Assert.Equal(4, handler.Requests.Count);

        Assert.Equal("expired-playback-token",
            handler.Requests[1].Token);

        Assert.Equal("fresh-playback-token",
            handler.Requests[3].Token);

        Assert.Equal(handler.Requests[1].Body,
            handler.Requests[3].Body);

        Assert.Equal("POST", handler.Requests[3].Method);

        Assert.Equal("new-session",
            result.GetProperty("PlaySessionId").GetString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("../invalid")]
    [InlineData("invalid-item")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task RejectsInvalidPlaybackItemIds(string itemId)
    {
        using var handler = new FakeHandler();

        using var client = new RemoteJellyfinClient(
            "https://playback-invalid-id.test",
            "mirror", "test-password", handler);

        using var request = System.Text.Json.JsonDocument.Parse("{}");

        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.GetPlaybackInfoAsync(
                itemId,
                request.RootElement,
                CancellationToken.None));

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task RejectsNonObjectPlaybackRequests()
    {
        using var handler = new FakeHandler();

        using var client = new RemoteJellyfinClient(
            "https://playback-invalid-body.test",
            "mirror", "test-password", handler);

        using var request = System.Text.Json.JsonDocument.Parse("[]");

        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.GetPlaybackInfoAsync(
                "af4f63fa7397c7a484f34706be604a27",
                request.RootElement,
                CancellationToken.None));

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ReportsRemotePlaybackApiFailure()
    {
        using var handler = new FakeHandler()
            .EnqueueLogin("playback-failure-token")
            .EnqueueStatus(HttpStatusCode.Forbidden);

        using var client = new RemoteJellyfinClient(
            "https://playback-forbidden.test",
            "mirror", "test-password", handler);

        using var request = System.Text.Json.JsonDocument.Parse("{}");

        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.GetPlaybackInfoAsync(
                "af4f63fa7397c7a484f34706be604a27",
                request.RootElement,
                CancellationToken.None));

        Assert.Equal(HttpStatusCode.Forbidden, error.StatusCode);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task RejectsInvalidPlaybackApiResponse()
    {
        using var handler = new FakeHandler()
            .EnqueueLogin("invalid-response-token")
            .EnqueueJson("[]");

        using var client = new RemoteJellyfinClient(
            "https://playback-invalid-response.test",
            "mirror", "test-password", handler);

        using var request = System.Text.Json.JsonDocument.Parse("{}");

        await Assert.ThrowsAsync<System.Text.Json.JsonException>(() =>
            client.GetPlaybackInfoAsync(
                "af4f63fa7397c7a484f34706be604a27",
                request.RootElement,
                CancellationToken.None));
    }

    private sealed record RequestRecord(string Method, string Path, string? Token, string? Body);

    /// <summary>Message handler that replays scripted responses and records what the client sent.</summary>
    [Theory]
    [InlineData(false, RemotePlaybackMethod.DirectPlay)]
    [InlineData(true, RemotePlaybackMethod.Transcode)]
    public async Task AdaptiveNegotiationUsesRemoteIdentityAndReturnsOnlyTheMethod(
        bool post, RemotePlaybackMethod expected)
    {
        using var handler = new FakeHandler()
            .EnqueueLogin("adaptive-account-token")
            .EnqueueJson("""
                {
                  "MediaSources": [{
                    "Id": "source",
                    "SupportsDirectPlay": true,
                    "SupportsTranscoding": true,
                    "TranscodingUrl": "/master.m3u8?api_key=adaptive-account-token"
                  }]
                }
                """);
        var instance = new SourceInstance
        {
            BaseUrl = $"https://adaptive-{post}.test/jellyfin",
            Username = "mirror",
            Password = "mock-password"
        };
        var mapping = new RemoteItemMapping { RemoteItemId = "af4f63fa7397c7a484f34706be604a27" };
        var request = post ? RemotePlaybackRequestBuilder.Build(JsonSerializer.SerializeToElement(new
        {
            UserId = Guid.NewGuid(),
            EnableDirectPlay = false,
            StartTimeTicks = 10000L,
            DeviceProfile = new { Name = "Mock client" }
        })) : (JsonElement?)null;

        var method = await RemoteAdaptiveNegotiator.NegotiateAsync(
            instance, mapping, request, CancellationToken.None, handler);

        Assert.Equal(expected, method);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal("/jellyfin/Users/AuthenticateByName", handler.Requests[0].Path);
        var sent = handler.Requests[1];
        Assert.Equal(post ? "POST" : "GET", sent.Method);
        Assert.Equal("/jellyfin/Items/af4f63fa7397c7a484f34706be604a27/PlaybackInfo", sent.Path);
        Assert.Equal("adaptive-account-token", sent.Token);
        if (post)
        {
            using var body = JsonDocument.Parse(sent.Body!);
            Assert.False(body.RootElement.TryGetProperty("UserId", out _));
            Assert.False(body.RootElement.GetProperty("AutoOpenLiveStream").GetBoolean());
            Assert.Equal(10000, body.RootElement.GetProperty("StartTimeTicks").GetInt64());
            Assert.Equal("Mock client", body.RootElement.GetProperty("DeviceProfile").GetProperty("Name").GetString());
        }
        else
        {
            Assert.Null(sent.Body);
        }
    }

    [Fact]
    public async Task ChangedPasswordCannotReuseThePreviousRemoteToken()
    {
        const string url = "https://password-rotation.test";
        using var oldHandler = new FakeHandler().EnqueueLogin("old-token");
        using var newHandler = new FakeHandler().EnqueueLogin("new-token");
        using var previous = new RemoteJellyfinClient(url, "mirror", "old", oldHandler);
        using var updated = new RemoteJellyfinClient(url, "mirror", "new", newHandler);

        Assert.Equal("old-token", await previous.GetAccessTokenAsync(CancellationToken.None));
        Assert.Equal("new-token", await updated.GetAccessTokenAsync(CancellationToken.None));
        Assert.Single(newHandler.Requests);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WebNegotiationUsesRefreshedTokenAndChecksAccountPolicy(bool administrator)
    {
        var instance = RemoteWebDirectPlaybackTests.NewInstance();
        instance.BaseUrl = $"https://remote-web-refresh-{administrator}.test/jellyfin";
        using var handler = new FakeHandler().EnqueueLogin("expired-token")
            .EnqueueStatus(HttpStatusCode.Unauthorized).EnqueueLogin("refreshed-token")
            .EnqueueJson(RemoteWebDirectPlaybackTests.Response)
            .EnqueueJson(administrator
                ? """{"Name":"private-account","Policy":{"IsAdministrator":true,"IsDisabled":false}}"""
                : """{"Name":"private-account","Policy":{"IsAdministrator":false,"IsDisabled":false}}""");
        var result = await RemoteAdaptiveNegotiator.NegotiateWebAsync(instance, RemoteWebDirectPlaybackTests.Mapping,
            Guid.NewGuid(), RemoteWebDirectPlaybackTests.Request("""{"DeviceProfile":{},"StartTimeTicks":1200000}"""),
            CancellationToken.None, handler);

        Assert.Equal("/jellyfin/Users/Me", handler.Requests[4].Path);
        Assert.Equal("refreshed-token", handler.Requests[4].Token);
        if (administrator)
        {
            Assert.Null(result);
        }
        else
        {
            Assert.NotNull(result);
            Assert.Contains("ApiKey=refreshed-token", Assert.Single(result.MediaSources).Path, StringComparison.Ordinal);
        }
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> _responses = new();
        private readonly List<RequestRecord> _requests = new();

        public IReadOnlyList<RequestRecord> Requests => _requests;

        public FakeHandler Enqueue(Func<HttpRequestMessage, HttpResponseMessage> response)
        {
            _responses.Enqueue(response);
            return this;
        }

        public FakeHandler EnqueueJson(string json)
            => Enqueue(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });

        public FakeHandler EnqueueStatus(HttpStatusCode status)
            => Enqueue(_ => new HttpResponseMessage(status));

        public FakeHandler EnqueueLogin(string accessToken)
            => EnqueueJson($"{{\"AccessToken\":\"{accessToken}\"}}");

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.False(request.Headers.Contains("X-Emby-Token"));
            Assert.False(request.Headers.Contains("X-Emby-Authorization"));

            var authorization = request.Headers.TryGetValues(
                "Authorization", out var values)
                ? values.Single()
                : string.Empty;

            Assert.StartsWith(
                RemoteJellyfinClient.BuildAuthorizationHeader(),
                authorization,
                StringComparison.Ordinal);

            var match = System.Text.RegularExpressions.Regex.Match(
                authorization, ", Token=\"([^\"]+)\"$");

            var token = match.Success
                ? match.Groups[1].Value
                : null;
            var body = request.Content?.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult();
            _requests.Add(new RequestRecord(request.Method.Method, request.RequestUri!.PathAndQuery, token, body));

            if (_responses.Count == 0)
            {
                throw new InvalidOperationException($"Unexpected request: {request.Method} {request.RequestUri}");
            }

            return Task.FromResult(_responses.Dequeue()(request));
        }
    }
}
