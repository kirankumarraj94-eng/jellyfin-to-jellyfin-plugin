using System.Text.Json;
using JellyfinToJellyfin.Configuration;
using JellyfinToJellyfin.Services.Remote;

namespace JellyfinToJellyfin.Services.Playback;

internal static class RemoteAdaptiveNegotiator
{
    internal static bool IsValidBaseUrl(string? value)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && uri.Host.Length > 0
            && uri.UserInfo.Length == 0
            && !value!.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '\\' or '?' or '#');

    internal static async Task<RemotePlaybackMethod> NegotiateAsync(
        SourceInstance instance,
        RemoteItemMapping mapping,
        JsonElement? request,
        CancellationToken cancellationToken,
        HttpMessageHandler? handler = null)
    {
        var (raw, _) = await RequestAsync(instance, mapping, request, cancellationToken, handler).ConfigureAwait(false);
        var response = RemotePlaybackResponseParser.Parse(raw);

        return RemotePlaybackSelector.Select(
            response,
            IsAllowed(request, "EnableDirectPlay"),
            IsAllowed(request, "EnableDirectStream"),
            IsAllowed(request, "EnableTranscoding")).Method;
    }

    internal static async Task<MediaBrowser.Model.MediaInfo.PlaybackInfoResponse?> NegotiateWebAsync(
        SourceInstance instance, RemoteItemMapping mapping, Guid itemId, JsonElement? request,
        CancellationToken cancellationToken, HttpMessageHandler? handler = null,
        Func<RemoteHlsDelivery, MediaBrowser.Model.MediaInfo.PlaybackInfoResponse?>? publishHls = null)
    {
        if (!instance.AllowRemoteAccountTokenDelivery || instance.PlaybackMode != "RemoteAdaptive"
            || !instance.Enabled || request is null)
        {
            return null;
        }

        if (instance.EnableRemoteHls && Guid.TryParse(mapping.RemoteItemId, out var sourceId)
            && (request.Value.TryGetProperty("AudioStreamIndex", out _)
                || request.Value.TryGetProperty("SubtitleStreamIndex", out _)))
        {
            // Jellyfin 12.4 applies requested tracks only to the matching remote source.
            request = RemotePlaybackRequestBuilder.Build(request.Value, remoteMediaSourceId: sourceId);
        }

        var (raw, token) = await RequestAsync(instance, mapping, request, cancellationToken, handler, verifyAccount: true).ConfigureAwait(false);
        // Android 2.7.x Media3 interprets every HTTP Direct Play source as
        // HLS, even when Path points to a progressive MP4/MKV stream.
        // Prefer a real negotiated HLS playlist for the Integrated player.
        // Other clients continue through the existing direct/HLS path.
        var androidHls = AndroidIntegratedHlsPlayback.Build(instance, mapping, itemId, request, raw, token);
        if (androidHls is not null)
        {
            return androidHls;
        }

        var direct = RemoteWebDirectPlayback.Build(instance, mapping, itemId, request, raw, token);
        if (direct is not null || publishHls is null || token is null)
        {
            return direct;
        }

        var hls = RemoteHlsDelivery.Create(instance, mapping, request.Value, raw, token);
        return hls is null ? null : publishHls(hls);
    }

    private static async Task<(JsonElement Response, string? Token)> RequestAsync(
        SourceInstance instance, RemoteItemMapping mapping, JsonElement? request,
        CancellationToken cancellationToken, HttpMessageHandler? handler, bool verifyAccount = false)
    {
        if (!IsValidBaseUrl(instance.BaseUrl) || string.IsNullOrWhiteSpace(instance.Username))
        {
            throw new InvalidOperationException("RemoteAdaptive requires a configured HTTPS server and remote user.");
        }

        using var client = new RemoteJellyfinClient(instance.BaseUrl, instance.Username, instance.Password, handler);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var response = await client.GetPlaybackInfoAsync(mapping.RemoteItemId, request, timeout.Token).ConfigureAwait(false);
        var token = client.AccessToken;
        if (verifyAccount && !await client.IsNonAdministratorAccountAsync(timeout.Token).ConfigureAwait(false))
        {
            return (response, null);
        }

        // A refreshed token may belong to a different account session than the negotiation.
        return (response, client.AccessToken == token ? token : null);
    }

    private static bool IsAllowed(JsonElement? request, string name)
        => request is not { } body || !body.TryGetProperty(name, out var flag) || flag.GetBoolean();
}
