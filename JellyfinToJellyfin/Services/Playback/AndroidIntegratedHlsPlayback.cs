using System.Text.Json;
using JellyfinToJellyfin.Configuration;
using MediaBrowser.Model.MediaInfo;
using MediaBrowser.Model.Dlna;
using MediaBrowser.Model.Entities;

namespace JellyfinToJellyfin.Services.Playback;

/// <summary>
/// Jellyfin Android 2.7.x unconditionally treats HTTP direct-play sources as HLS.
/// Give its integrated player a *real, negotiated* HLS playlist rather than
/// letting it parse a progressive MP4/MKV source as an m3u8 manifest.
/// </summary>
internal static class AndroidIntegratedHlsPlayback
{
    internal static bool IsIntegratedPlayerProfile(JsonElement? request)
    {
        if (request is not { } body
            || !body.TryGetProperty("DeviceProfile", out var profile)
            || profile.ValueKind != JsonValueKind.Object
            || !profile.TryGetProperty("Name", out var name)
            || name.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        return string.Equals(name.GetString(), "Jellyfin for Android", StringComparison.Ordinal);
    }

    internal static PlaybackInfoResponse? Build(
        SourceInstance instance, RemoteItemMapping mapping, Guid itemId,
        JsonElement? request, JsonElement remoteResponse, string? token)
    {
        if (!IsIntegratedPlayerProfile(request)
            || !instance.EnableRemoteHls
            || !instance.AllowRemoteAccountTokenDelivery
            || instance.PlaybackMode != "RemoteAdaptive"
            || !instance.Enabled
            || string.IsNullOrWhiteSpace(token)
            || request is not { } body
            || (body.TryGetProperty("EnableDirectPlay", out var direct) && direct.ValueKind == JsonValueKind.False))
        {
            return null;
        }

        // HLS is only offered when the remote server actually negotiated a
        // validated playlist for this item, source, session and account.
        var delivery = RemoteHlsDelivery.Create(instance, mapping, body, remoteResponse, token);
        if (delivery is null)
        {
            return null;
        }

        var source = delivery.Source;
        source.Id = itemId.ToString("N");
        source.Name = "Remote HLS (Android)";
        source.Path = delivery.Url;
        source.Protocol = MediaProtocol.Http;
        source.Container = "m3u8";
        source.TranscodingUrl = null;
        source.SupportsDirectPlay = true;
        source.SupportsDirectStream = false;
        source.SupportsTranscoding = false;
        source.SupportsProbing = false;

        // The Android client chooses HTTP Direct Play, for which its Media3
        // player *forces* application/x-mpegURL. No local video-byte relay.
        // Remote transcoding may persist until the remote server's idle timeout.
        return new PlaybackInfoResponse
        {
            PlaySessionId = Guid.NewGuid().ToString("N"),
            MediaSources = [source]
        };
    }
}
