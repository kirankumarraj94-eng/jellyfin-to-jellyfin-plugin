using System.Text.Json;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.MediaInfo;

namespace JellyfinToJellyfin.Services.Playback;

internal static class ProtectedDirectPlayback
{
    internal static PlaybackInfoResponse? Build(
        Guid itemId, long? runtimeTicks, string template, RemoteItemMapping mapping, JsonElement? preferences)
    {
        if (preferences is { } request
            && (request.TryGetProperty("EnableDirectPlay", out var enable) && !enable.GetBoolean()
                || request.TryGetProperty("SubtitleStreamIndex", out var subtitle) && subtitle.GetInt32() >= 0
                || request.TryGetProperty("AudioStreamIndex", out var audio) && audio.GetInt32() >= 0
                || request.TryGetProperty("AlwaysBurnInSubtitleWhenTranscoding", out var burn) && burn.GetBoolean()))
        {
            return null;
        }

        var url = Configuration.DirectPlaybackUrl.Build(template, mapping.RemoteItemId, mapping.MediaKind);
        var container = Path.GetExtension(new Uri(url).AbsolutePath).TrimStart('.').ToLowerInvariant();
        if (container is not ("mp4" or "m4v" or "mkv" or "webm" or "mov" or "m3u8" or "mp3" or "m4a" or "aac" or "flac" or "ogg" or "wav"))
        {
            return null;
        }

        return new PlaybackInfoResponse
        {
            PlaySessionId = Guid.NewGuid().ToString("N"),
            MediaSources =
            [
                new MediaSourceInfo
                {
                    Id = itemId.ToString("N"),
                    Name = "Protected Direct",
                    Path = url,
                    Protocol = MediaProtocol.Http,
                    Container = container,
                    IsRemote = true,
                    RunTimeTicks = runtimeTicks,
                    SupportsDirectPlay = true,
                    SupportsDirectStream = false,
                    SupportsTranscoding = false,
                    SupportsProbing = false,
                    RequiredHttpHeaders = new Dictionary<string, string>()
                }
            ]
        };
    }
}
