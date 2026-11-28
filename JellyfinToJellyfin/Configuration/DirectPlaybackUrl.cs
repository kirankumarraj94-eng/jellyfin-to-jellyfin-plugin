namespace JellyfinToJellyfin.Configuration;

/// <summary>
/// Validates and expands administrator-approved media URL templates.
/// </summary>
public static class DirectPlaybackUrl
{
    public static bool IsValidMode(string? mode)
        => mode is "Proxy" or "Direct";

    public static string Build(
        string template, string itemId, string kind)
    {
        if (string.IsNullOrWhiteSpace(template)
            || !template.Contains("{itemId}", StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "Direct media URL must contain {itemId}.");
        }

        if (string.IsNullOrWhiteSpace(itemId))
        {
            throw new ArgumentException("Item id is required.");
        }

        if (kind is not ("video" or "audio"))
        {
            throw new ArgumentException("Invalid media kind.");
        }

        var url = template
            .Replace("{itemId}", Uri.EscapeDataString(itemId),
                StringComparison.Ordinal)
            .Replace("{kind}", kind, StringComparison.Ordinal);

        if (url.Any(char.IsWhiteSpace)
            || url.Contains('{')
            || url.Contains('}')
            || url.Contains('\\')
            || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || string.IsNullOrEmpty(uri.Host)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Fragment)
            || !string.IsNullOrEmpty(uri.Query))
        {
            throw new ArgumentException(
                "Direct media URL must be HTTPS, without credentials, query strings or fragments.");
        }

        return uri.AbsoluteUri;
    }
}
