using Jellyfin.Data;
using Jellyfin.Database.Implementations.Enums;
using JellyfinToJellyfin.Services.Playback;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace JellyfinToJellyfin.Api;

[ApiController]
[Route("JellyfinToJellyfin/remote-hls")]
public sealed class RemoteHlsController(
    RemoteHlsSessions sessions, ILibraryManager libraries, IUserManager users, RemoteItemResolver resolver, TrustedLanHlsAccess lanAccess) : ControllerBase
{
    internal const string CookieName = "j2j-hls";
    internal static string RouteFor(Guid id) => $"/JellyfinToJellyfin/remote-hls/{id:N}/master.m3u8";

    // Stock Web does not send a Jellyfin Authorization header with HLS media requests.
    [AllowAnonymous]
    [HttpGet("{id:guid}/master.m3u8")]
    public async Task<IActionResult> GetMaster(Guid id, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        var entry = sessions.Find(id, Request.Cookies[CookieName]);
        var configuration = Plugin.Instance?.Configuration;
        if (entry is null || configuration is null)
        {
            return NotFound();
        }

        var user = users.GetUserById(entry.UserId);
        var item = libraries.GetItemById<BaseItem>(entry.ItemId, entry.UserId);
        if (user is null || user.HasPermission(PermissionKind.IsDisabled) || item is null || item.GetPlayAccess(user) != PlayAccess.Full)
        {
            return NotFound();
        }

        var resolution = await resolver.ResolveAsync(item.Path, configuration, cancellationToken).ConfigureAwait(false);
        if (resolution is not { Status: RemoteItemResolutionStatus.Resolved,
                Instance: { AllowRemoteAccountTokenDelivery: true, EnableRemoteHls: true, PlaybackMode: "RemoteAdaptive" } source }
            || source.Id != entry.InstanceId
            || !string.Equals(source.BaseUrl.TrimEnd('/'), entry.Delivery.BaseUrl, StringComparison.Ordinal)
            || !string.Equals(resolution.Mapping?.RemoteItemId, entry.Delivery.RemoteItemId, StringComparison.OrdinalIgnoreCase))
        {
            return NotFound();
        }

        if (!entry.CanRedeem(Request.IsHttps, Request.IsHttps ? null : lanAccess.GetPeer(HttpContext, source)))
        {
            return NotFound();
        }

        if (!sessions.Activate(entry))
        {
            return NotFound();
        }

        // This action does not make any upstream media request or return a media body.
        return RedirectPreserveMethod(entry.Delivery.Url);
    }
}
