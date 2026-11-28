using MediaBrowser.Model.Dto;
using MediaBrowser.Model.MediaInfo;

namespace JellyfinToJellyfin.Services.Playback;

public static class ExternalHlsExperiment
{
    public const string TestUrl =
        "https://devstreaming-cdn.apple.com/videos/streaming/examples/img_bipbop_adv_example_ts/master.m3u8";

    public static bool IsEnabled =>
        string.Equals(
            Environment.GetEnvironmentVariable(
                "J2J_HLS_EXPERIMENT_ENABLED"),
            "true",
            StringComparison.OrdinalIgnoreCase);

    public static bool IsTarget(
        Guid itemId,
        Guid authenticatedUserId,
        Guid effectiveUserId)
    {
        return MatchesTarget(
            IsEnabled,
            Environment.GetEnvironmentVariable(
                "J2J_HLS_EXPERIMENT_ITEM_ID"),
            Environment.GetEnvironmentVariable(
                "J2J_HLS_EXPERIMENT_USER_ID"),
            itemId,
            authenticatedUserId,
            effectiveUserId);
    }

    public static bool MatchesTarget(
        bool enabled,
        string? configuredItemId,
        string? configuredUserId,
        Guid itemId,
        Guid authenticatedUserId,
        Guid effectiveUserId)
    {
        return enabled
            && Guid.TryParse(configuredItemId, out var targetItem)
            && Guid.TryParse(configuredUserId, out var targetUser)
            && targetItem != Guid.Empty
            && targetUser != Guid.Empty
            && targetItem == itemId
            && targetUser == authenticatedUserId
            && targetUser == effectiveUserId;
    }

    public static PlaybackInfoResponse Build(Guid itemId)
    {
        if (itemId == Guid.Empty)
        {
            throw new ArgumentException(
                "A valid local item identifier is required.",
                nameof(itemId));
        }

        var source = new MediaSourceInfo
        {
            Id = itemId.ToString("N"),
            Name = "External HLS Experiment",
            Protocol = MediaProtocol.Http,
            Path = TestUrl,
            Container = "m3u8",
            IsRemote = true,

            SupportsDirectPlay = true,
            SupportsDirectStream = false,
            SupportsTranscoding = false,
            SupportsProbing = false,

            RequiresOpening = false,
            RequiresClosing = false,
            RequiresLooping = false,
            IsInfiniteStream = false,

            RequiredHttpHeaders =
                new Dictionary<string, string>()
        };

        return new PlaybackInfoResponse
        {
            PlaySessionId = Guid.NewGuid().ToString("N"),
            MediaSources = new[] { source }
        };
    }
}
