using System.Text.Json;
using System.Text.Json.Serialization;
using JellyfinToJellyfin.Configuration;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Dlna;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.MediaInfo;
using Microsoft.AspNetCore.WebUtilities;

namespace JellyfinToJellyfin.Services.Playback;

internal static class RemoteWebDirectPlayback
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    internal static PlaybackInfoResponse? Build(
        SourceInstance instance, RemoteItemMapping mapping, Guid itemId, JsonElement? request,
        JsonElement remoteResponse, string? token)
    {
        if (!instance.AllowRemoteAccountTokenDelivery || instance.PlaybackMode != "RemoteAdaptive"
            || !instance.Enabled || !RemoteAdaptiveNegotiator.IsValidBaseUrl(instance.BaseUrl)
            || string.IsNullOrWhiteSpace(token) || !Guid.TryParse(mapping.RemoteItemId, out var remoteItemId)
            || remoteItemId == Guid.Empty || request is not { } preferences
            || !preferences.TryGetProperty("DeviceProfile", out _)
            || (preferences.TryGetProperty("EnableDirectPlay", out var direct) && !direct.GetBoolean())
            || (preferences.TryGetProperty("AlwaysBurnInSubtitleWhenTranscoding", out var burn) && burn.GetBoolean()))
        {
            return null;
        }

        var remote = ReadResponse(remoteResponse);
        if (remote is null || remote.ErrorCode is not null || remote.MediaSources is null)
        {
            return null;
        }

        var localSessionId = Guid.NewGuid().ToString("N");
        var kind = mapping.MediaKind == "audio" ? "Audio" : "Videos";
        var baseUrl = instance.BaseUrl.TrimEnd('/');
        foreach (var source in remote.MediaSources)
        {
            if (source is null || !source.SupportsDirectPlay || source.Protocol != MediaProtocol.File
                || source.IsRemote || source.RequiresOpening || source.RequiresClosing
                || source.VideoType is VideoType.BluRay or VideoType.Dvd
                || !Guid.TryParse(source.Id, out var sourceId) || sourceId == Guid.Empty
                || string.IsNullOrWhiteSpace(source.Container)
                || source.Container.Any(c => !char.IsAsciiLetterOrDigit(c) && c != ','))
            {
                continue;
            }

            var streams = source.MediaStreams ?? [];
            // Static playback cannot force an alternate audio track or burn in subtitles.
            var originalAudio = streams.FirstOrDefault(s => s.Type == MediaStreamType.Audio && s.IsDefault)?.Index
                ?? streams.FirstOrDefault(s => s.Type == MediaStreamType.Audio)?.Index;
            if (preferences.TryGetProperty("AudioStreamIndex", out var audio) && audio.GetInt32() >= 0
                && audio.GetInt32() != originalAudio)
            {
                continue;
            }

            var requestedSubtitle = preferences.TryGetProperty("SubtitleStreamIndex", out var subtitle)
                ? subtitle.GetInt32()
                : source.DefaultSubtitleStreamIndex;
            var safeStreams = streams
                .Where(stream => stream.Type is MediaStreamType.Video or MediaStreamType.Audio
                    || (stream.Type == MediaStreamType.Subtitle && stream.IsTextSubtitleStream && stream.Index >= 0))
                .Select(stream => CopyStream(stream, baseUrl, remoteItemId, sourceId, token))
                .ToArray();
            if (requestedSubtitle is >= 0
                && !safeStreams.Any(stream => stream.Type == MediaStreamType.Subtitle && stream.Index == requestedSubtitle))
            {
                continue;
            }

            return new PlaybackInfoResponse
            {
                PlaySessionId = localSessionId,
                MediaSources =
                [
                    new MediaSourceInfo
                    {
                        Id = itemId.ToString("N"),
                        Name = "Remote Direct Play",
                        Path = QueryHelpers.AddQueryString($"{baseUrl}/{kind}/{remoteItemId:N}/stream",
                            new Dictionary<string, string?>
                            {
                                ["Static"] = "true",
                                ["MediaSourceId"] = source.Id,
                                ["ApiKey"] = token,
                                ["PlaySessionId"] = localSessionId
                            }),
                        Protocol = MediaProtocol.Http,
                        Container = source.Container,
                        RunTimeTicks = source.RunTimeTicks,
                        Bitrate = source.Bitrate,
                        MediaStreams = safeStreams,
                        DefaultAudioStreamIndex = originalAudio,
                        DefaultSubtitleStreamIndex = requestedSubtitle,
                        IsRemote = true,
                        SupportsDirectPlay = true,
                        SupportsDirectStream = false,
                        SupportsTranscoding = false,
                        SupportsProbing = false
                    }
                ]
            };
        }

        return null;
    }

    internal static PlaybackInfoResponse? ReadResponse(JsonElement response)
        => response.Deserialize<PlaybackInfoResponse>(JsonOptions);

    internal static MediaStream CopyStream(MediaStream stream, string baseUrl, Guid remoteItemId, Guid sourceId, string token)
    {
        var copy = new MediaStream
        {
            Type = stream.Type,
            Index = stream.Index,
            Codec = stream.Codec,
            Language = stream.Language,
            Width = stream.Width,
            Height = stream.Height,
            BitRate = stream.BitRate,
            Channels = stream.Channels,
            ChannelLayout = stream.ChannelLayout,
            SampleRate = stream.SampleRate,
            Profile = stream.Profile,
            Level = stream.Level,
            BitDepth = stream.BitDepth,
            AverageFrameRate = stream.AverageFrameRate,
            RealFrameRate = stream.RealFrameRate,
            IsDefault = stream.IsDefault,
            IsForced = stream.IsForced,
            IsHearingImpaired = stream.IsHearingImpaired
        };
        if (stream.Type == MediaStreamType.Subtitle)
        {
            copy.Codec = "vtt";
            copy.IsExternal = true;
            copy.SupportsExternalStream = true;
            copy.IsExternalUrl = true;
            copy.DeliveryMethod = SubtitleDeliveryMethod.External;
            copy.DeliveryUrl = QueryHelpers.AddQueryString(
                FormattableString.Invariant($"{baseUrl}/Videos/{remoteItemId:N}/{sourceId:N}/Subtitles/{stream.Index}/Stream.vtt"),
                "ApiKey", token);
        }

        return copy;
    }
}
