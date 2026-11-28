using System.Text.Json;
using System.Text.Json.Nodes;

namespace JellyfinToJellyfin.Services.Playback;

/// <summary>
/// Translates local playback requirements into a remote
/// Jellyfin PlaybackInfo request.
/// </summary>
public static class RemotePlaybackRequestBuilder
{
    private static readonly string[] AllowedProperties =
    {
        "DeviceProfile",
        "MaxStreamingBitrate",
        "StartTimeTicks",
        "AudioStreamIndex",
        "SubtitleStreamIndex",
        "MaxAudioChannels",
        "EnableDirectPlay",
        "EnableDirectStream",
        "EnableTranscoding",
        "AllowVideoStreamCopy",
        "AllowAudioStreamCopy",
        "AlwaysBurnInSubtitleWhenTranscoding"
    };

    public static JsonElement Build(
        JsonElement localRequest,
        Guid? remoteUserId = null, Guid? remoteMediaSourceId = null)
    {
        if (localRequest.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException(
                "Playback request must be a JSON object.",
                nameof(localRequest));
        }

        if (remoteUserId == Guid.Empty)
        {
            throw new ArgumentException(
                "Remote user ID must not be empty.",
                nameof(remoteUserId));
        }

        var result = new JsonObject();

        var properties = new Dictionary<string, JsonElement>(
            StringComparer.OrdinalIgnoreCase);

        foreach (var property in localRequest.EnumerateObject())
        {
            if (!properties.TryAdd(
                    property.Name, property.Value))
            {
                throw new ArgumentException(
                    "Duplicate playback request property.",
                    nameof(localRequest));
            }
        }

        foreach (var name in AllowedProperties)
        {
            if (!properties.TryGetValue(name, out var value)
                || value.ValueKind == JsonValueKind.Null)
            {
                continue;
            }

            ValidateProperty(name, value);

            result[name] = JsonNode.Parse(value.GetRawText());
        }

        if (remoteUserId.HasValue)
        {
            result["UserId"] =
                remoteUserId.Value.ToString("N");
        }

        if (remoteMediaSourceId is { } sourceId && sourceId != Guid.Empty)
        {
            result["MediaSourceId"] = sourceId.ToString("N");
        }

        // Initial implementation supports ordinary
        // on-demand media, not remote live TV.
        result["AutoOpenLiveStream"] = false;

        return JsonSerializer.SerializeToElement(result);
    }

    private static void ValidateProperty(
        string name,
        JsonElement value)
    {
        switch (name)
        {
            case "DeviceProfile":

                if (value.ValueKind != JsonValueKind.Object)
                {
                    throw new ArgumentException(
                        "DeviceProfile must be an object.");
                }

                break;

            case "MaxStreamingBitrate":
            case "MaxAudioChannels":

                if (value.ValueKind != JsonValueKind.Number
                    || !value.TryGetInt32(out var positive)
                    || positive <= 0)
                {
                    throw new ArgumentException(
                        $"{name} must be a positive integer.");
                }

                break;

            case "StartTimeTicks":

                if (value.ValueKind != JsonValueKind.Number
                    || !value.TryGetInt64(out var ticks)
                    || ticks < 0)
                {
                    throw new ArgumentException(
                        "StartTimeTicks must be non-negative.");
                }

                break;

            case "AudioStreamIndex":
            case "SubtitleStreamIndex":

                if (value.ValueKind != JsonValueKind.Number
                    || !value.TryGetInt32(out var index)
                    || index < -1)
                {
                    throw new ArgumentException(
                        $"{name} contains an invalid index.");
                }

                break;

            default:

                if (value.ValueKind != JsonValueKind.True
                    && value.ValueKind != JsonValueKind.False)
                {
                    throw new ArgumentException(
                        $"{name} must be a boolean.");
                }

                break;
        }
    }
}
