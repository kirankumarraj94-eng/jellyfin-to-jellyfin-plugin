using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;

namespace JellyfinToJellyfin.Services.Playback;

public sealed class PlaybackProbeActionFilter : IAsyncActionFilter
{
    private readonly ILogger<PlaybackProbeActionFilter> _logger;

    public PlaybackProbeActionFilter(
        ILogger<PlaybackProbeActionFilter> logger)
    {
        _logger = logger;
    }

    public async Task OnActionExecutionAsync(
        ActionExecutingContext context,
        ActionExecutionDelegate next)
    {
        if (context.ActionDescriptor is ControllerActionDescriptor action
            && string.Equals(
                action.ControllerName,
                "MediaInfo",
                StringComparison.OrdinalIgnoreCase)
            && action.ActionName.Contains(
                "PlaybackInfo",
                StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogInformation(
                "[J2J-PLAYBACK-PROBE] Intercepted {Method} {Controller}.{Action}; Authenticated={Authenticated}",
                context.HttpContext.Request.Method,
                action.ControllerName,
                action.ActionName,
                context.HttpContext.User.Identity?.IsAuthenticated == true);
        }

        // Preserve the original Jellyfin execution pipeline.
        await next().ConfigureAwait(false);
    }
}
