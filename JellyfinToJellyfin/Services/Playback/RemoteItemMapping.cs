namespace JellyfinToJellyfin.Services.Playback;

/// <summary>
/// Persistent identity of a mirrored remote media item.
/// Contains no authentication credentials.
/// </summary>
public sealed class RemoteItemMapping
{
    public int SchemaVersion { get; init; } = 1;

    public string InstanceId { get; init; } = string.Empty;

    public string RemoteItemId { get; init; } = string.Empty;

    public string RemoteLibraryId { get; init; } = string.Empty;

    public string MediaKind { get; init; } = string.Empty;

    public bool IsValid()
    {
        return SchemaVersion == 1
            && IsValidInstanceId(InstanceId)
            && Guid.TryParse(RemoteItemId, out var itemId)
            && itemId != Guid.Empty
            && Guid.TryParse(RemoteLibraryId, out var libraryId)
            && libraryId != Guid.Empty
            && MediaKind is "video" or "audio";
    }

    internal static bool IsValidInstanceId(string? value)
    {
        return !string.IsNullOrWhiteSpace(value)
            && value.Length <= 128
            && value.All(c =>
                char.IsAsciiLetterOrDigit(c)
                || c == '-'
                || c == '_');
    }
}
