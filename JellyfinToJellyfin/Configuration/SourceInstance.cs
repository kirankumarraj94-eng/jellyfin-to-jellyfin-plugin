using System;
using System.Collections.Generic;

using System.Text.Json.Serialization;
using System.Xml.Serialization;

namespace JellyfinToJellyfin.Configuration;

/// <summary>
/// A remote Jellyfin instance that this plugin mirrors content from.
/// </summary>
public class SourceInstance
{
    /// <summary>
    /// Gets or sets the instance identifier, used in the output folder and in stream URLs (e.g. "instancia1").
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a human friendly display name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the remote base URL (e.g. http://192.168.1.20:8096).
    /// </summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the user name used to log in on the remote server.
    /// Use a dedicated account without administrator rights: the plugin only needs read access to the
    /// libraries it mirrors. The resulting session token is kept in memory only.
    /// </summary>
    [JsonIgnore]
    public string Username { get; set; } = string.Empty;

    [XmlIgnore]
    [JsonPropertyName("Username")]
    public string? UsernameInput
    {
        set
        {
            Username = value ?? string.Empty;
            HasUsernameInput = true;
        }
    }

    internal bool HasUsernameInput { get; private set; }

    /// <summary>
    /// Gets or sets the password for <see cref="Username"/>. It is stored in the plugin configuration and
    /// never written to .strm files or exposed by the plugin API.
    /// </summary>
    [JsonIgnore]
    public string Password { get; set; } = string.Empty;

    /// <summary>Accepts a password in JSON configuration updates.</summary>
    [XmlIgnore]
    [JsonPropertyName("Password")]
    public string? PasswordInput
    {
        set
        {
            Password = value ?? string.Empty;
            HasPasswordInput = true;
        }
    }

    internal bool HasPasswordInput { get; private set; }

    internal bool MatchesRemoteUrl(string? baseUrl)
        => string.Equals(
            Services.Remote.RemoteJellyfinClient.NormalizeBaseUrl(BaseUrl),
            Services.Remote.RemoteJellyfinClient.NormalizeBaseUrl(baseUrl),
            StringComparison.Ordinal);

    internal bool MatchesRemoteAccount(string? baseUrl, string? username)
        => MatchesRemoteUrl(baseUrl) && string.Equals(Username.Trim(), username?.Trim(), StringComparison.Ordinal);

    /// <summary>
    /// Gets or sets the output base path for this instance. When empty, "{DefaultBasePath}/{Id}" is used.
    /// </summary>
    public string BasePath { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether this instance participates in scheduled/global syncs.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets a per-instance local base URL used inside .strm files. Overrides the global value when set.
    /// </summary>
    public string LocalServerUrl { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the playback mode: Proxy, Direct, or RemoteAdaptive.
    /// </summary>
    public string PlaybackMode { get; set; } = "Proxy";

    /// <summary>
    /// Gets or sets the authorized external media URL template.
    /// </summary>
    public string DirectMediaUrlTemplate { get; set; } = string.Empty;

    public bool AllowRemoteAccountTokenDelivery { get; set; }

    public bool EnableRemoteHls { get; set; }

    public bool AllowRemoteHlsOnTrustedLanHttp { get; set; }

    public string TrustedLanHttpSubnets { get; set; } = string.Empty;

    public string TrustedLanHttpOrigins { get; set; } = string.Empty;

    public bool ProtectDirectBandwidth { get; set; }

    public bool RequireProxyLink { get; set; }

    [JsonIgnore]
    public string ProxyLinkKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether posters/backdrops/artwork are downloaded from the remote.
    /// </summary>
    public bool DownloadImages { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether mirror files that no longer map to a remote item are deleted
    /// after a sync. Only generated .strm/.nfo files (and artwork when <see cref="DownloadImages"/> is set)
    /// inside the mapped library folder are touched, and the pass is skipped when the sync failed.
    /// </summary>
    public bool RemoveStaleFiles { get; set; }

    /// <summary>
    /// Gets or sets the mapping of remote libraries to local libraries.
    /// </summary>
    public List<LibraryMapping> Libraries { get; set; } = new();

    /// <summary>
    /// Gets or sets the last successful sync date (UTC).
    /// </summary>
    public DateTime? LastSyncUtc { get; set; }

    /// <summary>
    /// Gets or sets the last sync status message.
    /// </summary>
    public string LastSyncStatus { get; set; } = string.Empty;
}
