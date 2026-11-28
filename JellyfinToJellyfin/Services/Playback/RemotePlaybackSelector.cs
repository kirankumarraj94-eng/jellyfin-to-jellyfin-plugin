namespace JellyfinToJellyfin.Services.Playback;

public enum RemotePlaybackMethod
{
    Unavailable,
    DirectPlay,
    DirectStream,
    Transcode
}

public sealed record RemotePlaybackSelection(
    RemotePlaybackMethod Method,
    RemotePlaybackSource? Source = null);

public static class RemotePlaybackSelector
{
    public static RemotePlaybackSelection Select(
        RemotePlaybackResponse response,
        bool allowDirectPlay = true,
        bool allowDirectStream = true,
        bool allowTranscoding = true)
    {
        ArgumentNullException.ThrowIfNull(response);

        if (!response.IsSuccessful)
        {
            return new RemotePlaybackSelection(
                RemotePlaybackMethod.Unavailable);
        }

        if (allowDirectPlay)
        {
            var source = response.MediaSources
                .FirstOrDefault(s => s.SupportsDirectPlay);

            if (source is not null)
            {
                return new RemotePlaybackSelection(
                    RemotePlaybackMethod.DirectPlay,
                    source);
            }
        }

        if (allowDirectStream)
        {
            var source = response.MediaSources
                .FirstOrDefault(s =>
                    s.SupportsDirectStream
                    && s.HasTranscodingUrl);

            if (source is not null)
            {
                return new RemotePlaybackSelection(
                    RemotePlaybackMethod.DirectStream,
                    source);
            }
        }

        if (allowTranscoding)
        {
            var source = response.MediaSources
                .FirstOrDefault(s =>
                    s.SupportsTranscoding
                    && s.HasTranscodingUrl);

            if (source is not null)
            {
                return new RemotePlaybackSelection(
                    RemotePlaybackMethod.Transcode,
                    source);
            }
        }

        return new RemotePlaybackSelection(
            RemotePlaybackMethod.Unavailable);
    }
}
