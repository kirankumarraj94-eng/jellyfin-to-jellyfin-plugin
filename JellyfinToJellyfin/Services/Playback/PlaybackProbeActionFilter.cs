using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Library;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;

namespace JellyfinToJellyfin.Services.Playback;

public sealed class PlaybackProbeActionFilter : IAsyncActionFilter
{
    private readonly ILogger<PlaybackProbeActionFilter> _logger;
    private readonly ILibraryManager _libraryManager;
    private readonly IUserManager _userManager;
    private readonly RemoteItemResolver _resolver;

    public PlaybackProbeActionFilter(
        ILogger<PlaybackProbeActionFilter> logger,
        ILibraryManager libraryManager,
        IUserManager userManager,
        RemoteItemResolver resolver)
    {
        _logger = logger;
        _libraryManager = libraryManager;
        _userManager = userManager;
        _resolver = resolver;
    }

    public async Task OnActionExecutionAsync(
        ActionExecutingContext context,
        ActionExecutionDelegate next)
    {
        if (context.ActionDescriptor
                is not ControllerActionDescriptor action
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

        if (!NativePlaybackIdentity.TryGetAuthenticatedUserId(
                principal, out var authenticatedUserId))
        {
            context.Result = new UnauthorizedResult();
            return;
        }

        if (!context.ModelState.IsValid)
        {
            context.Result = new BadRequestResult();
            return;
        }

        if (!context.ActionArguments.TryGetValue(
                "itemId", out var rawItemId)
            || rawItemId is not Guid itemId
            || itemId == Guid.Empty)
        {
            context.Result = new BadRequestResult();
            return;
        }

        Guid? queryUserId = null;
        Guid? bodyUserId = null;

        if (context.ActionArguments.TryGetValue(
                "userId", out var rawQueryUserId)
            && rawQueryUserId is not null)
        {
            if (rawQueryUserId is not Guid parsedQueryUserId)
            {
                context.Result = new BadRequestResult();
                return;
            }

            queryUserId = parsedQueryUserId;
        }

        if (context.ActionArguments.TryGetValue(
                "playbackInfoDto", out var dto)
            && dto is not null)
        {
            // Avoid a compile-time dependency on Jellyfin.Api.
            var property = dto.GetType().GetProperty("UserId");

            if (property is null
                || property.PropertyType != typeof(Guid?))
            {
                _logger.LogWarning(
                    "[J2J-AUTH] Unsupported playback request DTO.");

                context.Result = new StatusCodeResult(500);
                return;
            }

            var value = property.GetValue(dto);

            if (value is Guid parsedBodyUserId)
            {
                bodyUserId = parsedBodyUserId;
            }
        }

        if (!NativePlaybackIdentity.TryResolveRequestedUser(
                authenticatedUserId,
                queryUserId,
                bodyUserId,
                principal.IsInRole("Administrator"),
                out var effectiveUserId))
        {
            context.Result = new StatusCodeResult(403);
            return;
        }

        var authenticatedUser =
            _userManager.GetUserById(authenticatedUserId);

        if (authenticatedUser is null)
        {
            context.Result = new UnauthorizedResult();
            return;
        }

        var effectiveUser =
            _userManager.GetUserById(effectiveUserId);

        if (effectiveUser is null)
        {
            context.Result = new NotFoundResult();
            return;
        }

        var item = _libraryManager.GetItemById<BaseItem>(
            itemId, effectiveUserId);

        if (item is null)
        {
            context.Result = new NotFoundResult();
            return;
        }

        if (item.GetPlayAccess(effectiveUser) != PlayAccess.Full)
        {
            context.Result = new StatusCodeResult(403);
            return;
        }

        // Phase 9D: restricted external HLS experiment.
        // Native identity, visibility and playback access
        // have already been validated above.
        if (ExternalHlsExperiment.IsTarget(
                itemId,
                authenticatedUserId,
                effectiveUserId))
        {
            _logger.LogInformation(
                "[J2J-HLS-EXPERIMENT] Returning external playback source.");

            context.Result = new OkObjectResult(
                ExternalHlsExperiment.Build(itemId));

            return;
        }

        var configuration = Plugin.Instance?.Configuration;

        if (configuration is null)
        {
            context.Result = new StatusCodeResult(503);
            return;
        }

        var resolution = await _resolver.ResolveAsync(
            item.Path,
            configuration,
            context.HttpContext.RequestAborted)
            .ConfigureAwait(false);

        var decision = RemotePlaybackPolicy.Evaluate(
            authenticated: true,
            identityVerified: true,
            requestedUserAllowed: true,
            itemVisible: true,
            playbackAllowed: true,
            resolutionStatus: resolution.Status,
            playbackMode: resolution.Instance?.PlaybackMode);

        switch (decision)
        {
            case RemotePlaybackDecision.ContinueNative:

                if (resolution.Status
                    == RemoteItemResolutionStatus.Resolved)
                {
                    _logger.LogInformation(
                        "[J2J-AUTH] Authorized remote item. Instance={InstanceId}; Mode={Mode}",
                        resolution.Instance!.Id,
                        resolution.Instance.PlaybackMode);
                }

                await next().ConfigureAwait(false);
                return;

            case RemotePlaybackDecision.Unauthorized:

                context.Result = new UnauthorizedResult();
                return;

            case RemotePlaybackDecision.NotFound:

                context.Result = new NotFoundResult();
                return;

            case RemotePlaybackDecision.Forbidden:

                _logger.LogWarning(
                    "[J2J-AUTH] Managed playback denied.");

                context.Result = new StatusCodeResult(403);
                return;

            case RemotePlaybackDecision.NegotiateRemote:

                // RemoteAdaptive must never fall back to
                // native local streaming.
                context.Result = new StatusCodeResult(503);
                return;

            case RemotePlaybackDecision.InvalidConfiguration:
            default:

                context.Result = new StatusCodeResult(500);
                return;
        }
    }
}
