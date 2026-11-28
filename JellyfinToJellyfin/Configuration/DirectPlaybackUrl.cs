namespace JellyfinToJellyfin.Configuration;

/// <summary>
/// Validates and expands administrator-approved media URL templates.
/// </summary>
public static class DirectPlaybackUrl
{
    public static bool IsValidMode(string? mode)
        => mode is "Proxy" or "Direct" or "RemoteAdaptive";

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

        var schemeEnd = template.IndexOf("://", StringComparison.Ordinal);
        var pathStart = schemeEnd >= 0
            ? template.IndexOf('/', schemeEnd + 3)
            : -1;

        if (pathStart < 0
            || template[..pathStart].Contains('{')
            || template[..pathStart].Contains('}'))
        {
            throw new ArgumentException(
                "Media placeholders must appear in the URL path.");
        }

        if (itemId is "." or ".."
            || itemId.Any(char.IsControl)
            || itemId.Contains('\\')
            || itemId.Contains('/'))
        {
            throw new ArgumentException("Invalid item id.");
        }

        var url = template
            .Replace("{itemId}", Uri.EscapeDataString(itemId),
                StringComparison.Ordinal)
            .Replace("{kind}", kind, StringComparison.Ordinal);

        if (url.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))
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
