using System.Text.Json;

namespace JellyfinToJellyfin.Services.Playback;

public static class RemotePlaybackResponseParser
{
    private static readonly JsonSerializerOptions Options =
        new()
        {
            PropertyNameCaseInsensitive = true
        };

    public static RemotePlaybackResponse Parse(
        JsonElement response)
    {
        if (response.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException(
                "Playback response must be a JSON object.",
                nameof(response));
        }

        var envelope =
            response.Deserialize<PlaybackEnvelope>(Options)
            ?? throw new JsonException(
                "Invalid playback response.");

        var sources = new List<RemotePlaybackSource>();

        var sourceIds = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase);

        foreach (var source in envelope.MediaSources
                     ?? Array.Empty<SourceEnvelope>())
        {
            if (source is null
                || string.IsNullOrWhiteSpace(source.Id))
            {
                throw new JsonException(
                    "Remote media source has no identifier.");
            }

            if (!sourceIds.Add(source.Id))
            {
                throw new JsonException(
                    "Duplicate remote media source identifier.");
            }

            if (source.Bitrate is < 0)
            {
                throw new JsonException(
                    "Invalid remote media bitrate.");
            }

            sources.Add(new RemotePlaybackSource
            {
                Id = source.Id,
                Container = source.Container,
                Bitrate = source.Bitrate,
                SupportsDirectPlay =
                    source.SupportsDirectPlay,
                SupportsDirectStream =
                    source.SupportsDirectStream,
                SupportsTranscoding =
                    source.SupportsTranscoding,
                TranscodingContainer =
                    source.TranscodingContainer,
                TranscodingSubProtocol =
                    source.TranscodingSubProtocol,
                HasTranscodingUrl =
                    !string.IsNullOrWhiteSpace(
                        source.TranscodingUrl)
            });
        }

        return new RemotePlaybackResponse
        {
            PlaySessionId = envelope.PlaySessionId,
            ErrorCode = envelope.ErrorCode,
            MediaSources = sources.AsReadOnly()
        };
    }

    private sealed class PlaybackEnvelope
    {
        public PlaybackEnvelope() { }

        public string? PlaySessionId { get; set; }

        public string? ErrorCode { get; set; }

        public SourceEnvelope[]? MediaSources { get; set; }
    }

    private sealed class SourceEnvelope
    {
        public SourceEnvelope() { }

        public string? Id { get; set; }

        public string? Container { get; set; }

        public long? Bitrate { get; set; }

        public bool SupportsDirectPlay { get; set; }

        public bool SupportsDirectStream { get; set; }

        public bool SupportsTranscoding { get; set; }

        public string? TranscodingContainer { get; set; }

        public string? TranscodingSubProtocol { get; set; }

        public string? TranscodingUrl { get; set; }
    }
}
