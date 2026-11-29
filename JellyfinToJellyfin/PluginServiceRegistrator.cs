using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Hosting;
using JellyfinToJellyfin.Services.Playback;
using JellyfinToJellyfin.Services;
using JellyfinToJellyfin.Tasks;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.DependencyInjection;

namespace JellyfinToJellyfin;

/// <summary>
/// Registers the plugin services with the Jellyfin service container.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        // Phase 7C: diagnostic playback interception.
        serviceCollection.AddSingleton<RemoteItemMappingStore>();
        serviceCollection.AddSingleton<RemoteItemResolver>();

        serviceCollection.AddSingleton<IStartupFilter, HlsConnectionCapture>();
        serviceCollection.AddSingleton<TrustedLanHlsAccess>();
        serviceCollection.AddSingleton<RemoteHlsSessions>();
        serviceCollection.AddHostedService(services => services.GetRequiredService<RemoteHlsSessions>());
        serviceCollection.AddScoped<PlaybackProbeActionFilter>();

        serviceCollection.Configure<MvcOptions>(options =>
        {
            options.Filters.AddService<PlaybackProbeActionFilter>();
        });

        serviceCollection.AddSingleton<SyncService>();
        serviceCollection.AddSingleton<IScheduledTask, LibrarySyncTask>();
        serviceCollection.AddHostedService<StartupSyncService>();
    }
}
