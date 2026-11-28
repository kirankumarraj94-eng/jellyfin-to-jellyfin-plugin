namespace JellyfinToJellyfin.Services.Playback;

public sealed class RemotePlaybackResponse
{
    public string? PlaySessionId { get; init; }

    public string? ErrorCode { get; init; }

    public IReadOnlyList<RemotePlaybackSource> MediaSources
        { get; init; } = Array.Empty<RemotePlaybackSource>();

    public bool IsSuccessful =>
        string.IsNullOrWhiteSpace(ErrorCode)
        && MediaSources.Count > 0;
}

public sealed class RemotePlaybackSource
{
    public string Id { get; init; } = string.Empty;

    public string? Container { get; init; }

    public long? Bitrate { get; init; }

    public bool SupportsDirectPlay { get; init; }

    public bool SupportsDirectStream { get; init; }

    public bool SupportsTranscoding { get; init; }

    public string? TranscodingContainer { get; init; }

    public string? TranscodingSubProtocol { get; init; }

    // Record availability without retaining a potentially
    // credential-bearing URL in this response model.
    public bool HasTranscodingUrl { get; init; }

    public bool CanPlay =>
        SupportsDirectPlay
        || ((SupportsDirectStream || SupportsTranscoding)
            && HasTranscodingUrl);
}
