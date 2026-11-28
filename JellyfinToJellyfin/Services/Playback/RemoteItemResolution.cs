using JellyfinToJellyfin.Configuration;

namespace JellyfinToJellyfin.Services.Playback;

public enum RemoteItemResolutionStatus
{
    NotManaged,
    Resolved,
    Rejected
}

public sealed record RemoteItemResolution(
    RemoteItemResolutionStatus Status,
    RemoteItemMapping? Mapping = null,
    SourceInstance? Instance = null,
    LibraryMapping? Library = null,
    string? Reason = null)
{
    public static RemoteItemResolution NotManaged()
        => new(RemoteItemResolutionStatus.NotManaged);

    public static RemoteItemResolution Rejected(string reason)
        => new(
            RemoteItemResolutionStatus.Rejected,
            Reason: reason);

    public static RemoteItemResolution Resolved(
        RemoteItemMapping mapping,
        SourceInstance instance,
        LibraryMapping library)
        => new(
            RemoteItemResolutionStatus.Resolved,
            mapping,
            instance,
            library);
}
