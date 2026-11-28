using System.Text.Json;
using Jellyfin.Data.Enums;
using JellyfinToJellyfin.Configuration;
using JellyfinToJellyfin.Services.Remote;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.MediaInfo;
using Microsoft.AspNetCore.WebUtilities;

namespace JellyfinToJellyfin.Services.Playback;

internal sealed record RemoteHlsDelivery(
    string BaseUrl, string Url, string Token, string DeviceId, string RemoteSessionId, string RemoteItemId, MediaSourceInfo Source)
{
    public override string ToString() => nameof(RemoteHlsDelivery);

    internal static RemoteHlsDelivery? Create(
        SourceInstance instance, RemoteItemMapping mapping, JsonElement request, JsonElement response, string token)
    {
        if (!instance.EnableRemoteHls || mapping.MediaKind != "video"
            || !request.TryGetProperty("DeviceProfile", out _)
            || !Guid.TryParse(mapping.RemoteItemId, out var item)
            || !RemoteAdaptiveNegotiator.IsValidBaseUrl(instance.BaseUrl))
        {
            return null;
        }

        var remote = RemoteWebDirectPlayback.ReadResponse(response);
        if (remote?.ErrorCode is not null || remote?.MediaSources is null
            || !Guid.TryParse(remote.PlaySessionId, out var playSessionId))
        {
            return null;
        }

        var compactRoute = $"/Videos/{item:N}/master.m3u8";
        var dashedRoute = $"/Videos/{item:D}/master.m3u8";
        foreach (var source in remote.MediaSources)
        {
            if (source is null || source.RequiresOpening || source.RequiresClosing || source.IsRemote
                || source.Protocol != MediaProtocol.File
                || !Guid.TryParse(source.Id, out var sourceId)
                || source.TranscodingSubProtocol != MediaStreamProtocol.hls
                || !(source.SupportsTranscoding && Allowed(request, "EnableTranscoding")
                    || source.SupportsDirectStream && Allowed(request, "EnableDirectStream")))
            {
                continue;
            }

            var raw = source.TranscodingUrl;
            if (string.IsNullOrEmpty(raw) || raw.Length > 8192
                || raw.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || c is '\\' or '#'))
            {
                continue;
            }

            var queryIndex = raw.IndexOf('?');
            if (queryIndex <= 0)
            {
                continue;
            }

            var route = raw[..queryIndex];
            if (!string.Equals(route, compactRoute, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(route, dashedRoute, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var query = QueryHelpers.ParseQuery(raw[queryIndex..]);
            if (query.Any(pair => pair.Value.Count != 1 || pair.Key.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-')
                    || pair.Value.ToString().Any(c => char.IsControl(c) || c is '/' or '\\'))
                || !Guid.TryParse(query["PlaySessionId"], out var querySession) || querySession != playSessionId
                || !Guid.TryParse(query["MediaSourceId"], out var querySource) || querySource != sourceId
                || !string.Equals(query["ApiKey"], token, StringComparison.Ordinal)
                || query.ContainsKey("LiveStreamId")
                || query.ContainsKey("StartTimeTicks"))
            {
                continue;
            }

            var deviceId = query["DeviceId"].ToString();
            if (!string.Equals(deviceId, RemoteJellyfinClient.DeviceId, StringComparison.Ordinal))
            {
                continue;
            }

            var audioIndex = source.DefaultAudioStreamIndex;
            if (query.TryGetValue("AudioStreamIndex", out var audio))
            {
                if (!int.TryParse(audio, out var parsedAudioIndex) || parsedAudioIndex < 0)
                {
                    continue;
                }

                audioIndex = parsedAudioIndex;
            }

            if (request.TryGetProperty("AudioStreamIndex", out var requestedAudio)
                && requestedAudio.GetInt32() >= 0 && requestedAudio.GetInt32() != audioIndex)
            {
                continue;
            }

            // Never use remote stream paths or subtitle URLs in the local response.
            var clean = new MediaSourceInfo
            {
                Name = "Remote HLS",
                Protocol = MediaProtocol.Http,
                Container = source.Container,
                TranscodingContainer = source.TranscodingContainer,
                TranscodingSubProtocol = MediaStreamProtocol.hls,
                SupportsDirectPlay = false,
                SupportsDirectStream = false,
                SupportsTranscoding = true,
                SupportsProbing = false,
                IsRemote = true,
                RunTimeTicks = source.RunTimeTicks,
                Bitrate = source.Bitrate,
                DefaultAudioStreamIndex = audioIndex,
                MediaStreams = (source.MediaStreams ?? [])
                    .Where(stream => stream.Type is MediaBrowser.Model.Entities.MediaStreamType.Audio or MediaBrowser.Model.Entities.MediaStreamType.Video)
                    .Select(stream => RemoteWebDirectPlayback.CopyStream(stream, "", Guid.Empty, Guid.Empty, ""))
                    .ToArray()
            };
            var requestedSubtitle = request.TryGetProperty("SubtitleStreamIndex", out var subtitle)
                ? subtitle.GetInt32() : source.DefaultSubtitleStreamIndex;
            if (requestedSubtitle is >= 0 && (!query.TryGetValue("SubtitleStreamIndex", out var encodedSubtitle)
                || !int.TryParse(encodedSubtitle, out var index) || index != requestedSubtitle
                || !string.Equals(query["SubtitleMethod"], "Encode", StringComparison.OrdinalIgnoreCase)))
            {
                // The first HLS path supports remote burn-in, not external HLS subtitle delivery.
                continue;
            }

            return new RemoteHlsDelivery(instance.BaseUrl.TrimEnd('/'),
                QueryHelpers.AddQueryString(instance.BaseUrl.TrimEnd('/') + route, query), token, deviceId,
                query["PlaySessionId"].ToString(), mapping.RemoteItemId, clean);
        }

        return null;
    }

    private static bool Allowed(JsonElement request, string name)
        => !request.TryGetProperty(name, out var flag) || flag.GetBoolean();
}
