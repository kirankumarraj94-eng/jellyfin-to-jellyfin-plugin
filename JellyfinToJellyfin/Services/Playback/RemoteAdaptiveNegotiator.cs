using System.Text.Json;
using JellyfinToJellyfin.Configuration;
using JellyfinToJellyfin.Services.Remote;

namespace JellyfinToJellyfin.Services.Playback;

internal static class RemoteAdaptiveNegotiator
{
    internal static bool IsValidBaseUrl(string? value)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && uri.Host.Length > 0
            && uri.UserInfo.Length == 0
            && !value!.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '\\' or '?' or '#');

    internal static async Task<RemotePlaybackMethod> NegotiateAsync(
        SourceInstance instance,
        RemoteItemMapping mapping,
        JsonElement? request,
        CancellationToken cancellationToken,
        HttpMessageHandler? handler = null)
    {
        if (!IsValidBaseUrl(instance.BaseUrl) || string.IsNullOrWhiteSpace(instance.Username))
        {
            throw new InvalidOperationException("RemoteAdaptive requires a configured HTTPS server and remote user.");
        }

        using var client = new RemoteJellyfinClient(
            instance.BaseUrl, instance.Username, instance.Password, handler, allowRedirects: false);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));

        // With no UserId override, Jellyfin uses the identity of the authenticated remote account.
        var response = RemotePlaybackResponseParser.Parse(
            await client.GetPlaybackInfoAsync(mapping.RemoteItemId, request, timeout.Token).ConfigureAwait(false));

        return RemotePlaybackSelector.Select(
            response,
            IsAllowed(request, "EnableDirectPlay"),
            IsAllowed(request, "EnableDirectStream"),
            IsAllowed(request, "EnableTranscoding")).Method;
    }

    private static bool IsAllowed(JsonElement? request, string name)
        => request is not { } body || !body.TryGetProperty(name, out var flag) || flag.GetBoolean();
}
