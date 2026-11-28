namespace JellyfinToJellyfin.Services.Playback;

public enum RemotePlaybackDecision
{
    ContinueNative,
    Unauthorized,
    Forbidden,
    NotFound,
    NegotiateRemote,
    InvalidConfiguration
}

/// <summary>
/// Evaluates authorization and routing decisions for remote playback.
/// Does not perform network requests or authenticate users itself.
/// </summary>
public static class RemotePlaybackPolicy
{
    public static RemotePlaybackDecision Evaluate(
        bool authenticated,
        bool identityVerified,
        bool requestedUserAllowed,
        bool itemVisible,
        bool playbackAllowed,
        RemoteItemResolutionStatus resolutionStatus,
        string? playbackMode)
    {
        if (!authenticated || !identityVerified)
        {
            return RemotePlaybackDecision.Unauthorized;
        }

        if (!requestedUserAllowed)
        {
            return RemotePlaybackDecision.Forbidden;
        }

        if (!itemVisible)
        {
            return RemotePlaybackDecision.NotFound;
        }

        if (!playbackAllowed)
        {
            return RemotePlaybackDecision.Forbidden;
        }

        return resolutionStatus switch
        {
            RemoteItemResolutionStatus.NotManaged =>
                RemotePlaybackDecision.ContinueNative,

            RemoteItemResolutionStatus.Rejected =>
                RemotePlaybackDecision.Forbidden,

            RemoteItemResolutionStatus.Resolved =>
                playbackMode switch
                {
                    "Proxy" =>
                        RemotePlaybackDecision.ContinueNative,

                    "Direct" =>
                        RemotePlaybackDecision.ContinueNative,

                    "RemoteAdaptive" =>
                        RemotePlaybackDecision.NegotiateRemote,

                    _ =>
                        RemotePlaybackDecision.InvalidConfiguration
                },

            _ => RemotePlaybackDecision.InvalidConfiguration
        };
    }
}
