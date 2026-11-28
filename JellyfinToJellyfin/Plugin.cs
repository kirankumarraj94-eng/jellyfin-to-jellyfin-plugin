using System;
using System.Collections.Generic;
using System.Globalization;
using JellyfinToJellyfin.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace JellyfinToJellyfin;

/// <summary>
/// The main Jellyfin to Jellyfin plugin.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    /// <summary>
    /// Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    /// <param name="applicationPaths">Instance of the <see cref="IApplicationPaths"/> interface.</param>
    /// <param name="xmlSerializer">Instance of the <see cref="IXmlSerializer"/> interface.</param>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    /// <inheritdoc />
    public override string Name => "Jellyfin to Jellyfin";

    /// <inheritdoc />
    public override Guid Id => Guid.Parse("8f3a1c2e-9b4d-4c6a-8e2f-7d1b5a9c3e4f");

    /// <summary>
    /// Gets the current plugin instance.
    /// </summary>
    public static Plugin? Instance { get; private set; }

    /// <inheritdoc />
    public override void UpdateConfiguration(BasePluginConfiguration configuration)
    {
        if (configuration is PluginConfiguration updated)
        {
            foreach (var instance in updated.Instances ?? [])
            {
                var existingSource = Configuration.Instances.FirstOrDefault(existing =>
                    string.Equals(existing.Id, instance.Id, StringComparison.OrdinalIgnoreCase));
                if (!instance.HasUsernameInput && string.IsNullOrEmpty(instance.Username)
                    && existingSource?.MatchesRemoteUrl(instance.BaseUrl) == true)
                {
                    instance.Username = existingSource.Username;
                }

                if (instance.RequireProxyLink)
                {
                    instance.ProxyLinkKey = existingSource is { ProxyLinkKey.Length: 64 }
                        && existingSource.MatchesRemoteAccount(instance.BaseUrl, instance.Username)
                        ? existingSource.ProxyLinkKey
                        : Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
                }

                if (!instance.HasPasswordInput && string.IsNullOrEmpty(instance.Password))
                {
                    var previous = Configuration.Instances.FirstOrDefault(existing =>
                        string.Equals(existing.Id, instance.Id, StringComparison.OrdinalIgnoreCase)
                        && existing.MatchesRemoteAccount(instance.BaseUrl, instance.Username));
                    instance.Password = previous?.Password ?? string.Empty;
                }
            }
        }

        base.UpdateConfiguration(configuration);
    }

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        return new[]
        {
            new PluginPageInfo
            {
                Name = Name,
                EmbeddedResourcePath = string.Format(CultureInfo.InvariantCulture, "{0}.Configuration.configPage.html", GetType().Namespace)
            }
        };
    }
}
