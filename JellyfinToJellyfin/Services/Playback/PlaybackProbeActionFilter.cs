using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;

namespace JellyfinToJellyfin.Services.Playback;

public sealed class PlaybackProbeActionFilter : IAsyncActionFilter
{
    private readonly ILogger<PlaybackProbeActionFilter> _logger;
    private readonly ILibraryManager _libraryManager;
    private readonly RemoteItemResolver _resolver;

    public PlaybackProbeActionFilter(
        ILogger<PlaybackProbeActionFilter> logger,
        ILibraryManager libraryManager,
        RemoteItemResolver resolver)
    {
        _logger = logger;
        _libraryManager = libraryManager;
        _resolver = resolver;
    }

    public async Task OnActionExecutionAsync(
        ActionExecutingContext context,
        ActionExecutionDelegate next)
    {
        if (context.ActionDescriptor is not ControllerActionDescriptor action
            || !string.Equals(
                action.ControllerName,
                "MediaInfo",
                StringComparison.OrdinalIgnoreCase)
            || !action.ActionName.Contains(
                "PlaybackInfo",
                StringComparison.OrdinalIgnoreCase))
        {
            await next().ConfigureAwait(false);
            return;
        }

        var principal = context.HttpContext.User;

        if (principal.Identity?.IsAuthenticated != true)
        {
            context.Result = new UnauthorizedResult();
            return;
        }

        if (!context.ActionArguments.TryGetValue(
                "itemId", out var rawItemId)
            || !Guid.TryParse(
                rawItemId?.ToString(), out var itemId)
            || itemId == Guid.Empty)
        {
            // Preserve native model validation.
            await next().ConfigureAwait(false);
            return;
        }

        // Jellyfin's authenticated user identity.
        var rawUserId = principal.FindFirst("Jellyfin-UserId")?.Value;

        if (!Guid.TryParse(rawUserId, out var userId)
            || userId == Guid.Empty)
        {
            // Do not assume another identity or bypass
            // Jellyfin's native authorization pipeline.
            _logger.LogWarning(
                "[J2J-AUTH] Native user identity unavailable.");

            await next().ConfigureAwait(false);
            return;
        }

        var item = _libraryManager.GetItemById<BaseItem>(
            itemId, userId);

        if (item is null)
        {
            context.Result = new NotFoundResult();
            return;
        }

        var configuration = Plugin.Instance?.Configuration;

        if (configuration is null)
        {
            await next().ConfigureAwait(false);
            return;
        }

        var resolution = await _resolver.ResolveAsync(
            item.Path,
            configuration,
            context.HttpContext.RequestAborted)
            .ConfigureAwait(false);

        switch (resolution.Status)
        {
            case RemoteItemResolutionStatus.NotManaged:

                await next().ConfigureAwait(false);
                return;

            case RemoteItemResolutionStatus.Rejected:

                _logger.LogWarning(
                    "[J2J-AUTH] Managed playback rejected: {Reason}",
                    resolution.Reason);

                context.Result = new StatusCodeResult(403);
                return;

            case RemoteItemResolutionStatus.Resolved:

                _logger.LogInformation(
                    "[J2J-AUTH] Remote item resolved. Instance={InstanceId}; Mode={Mode}; Kind={Kind}",
                    resolution.Instance!.Id,
                    resolution.Instance.PlaybackMode,
                    resolution.Mapping!.MediaKind);

                // Phase 8E: diagnostic integration only.
                // Remote negotiation will replace this
                // pass-through in the next phase.
                await next().ConfigureAwait(false);
                return;

            default:

                context.Result = new StatusCodeResult(500);
                return;
        }
    }
}
