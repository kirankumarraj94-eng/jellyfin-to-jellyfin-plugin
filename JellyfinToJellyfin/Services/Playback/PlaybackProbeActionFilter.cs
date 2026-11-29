using System.Text.Json;
using JellyfinToJellyfin.Api;
using JellyfinToJellyfin.Configuration;
using MediaBrowser.Model.MediaInfo;
using MediaBrowser.Model.Session;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using MediaBrowser.Controller.Devices;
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
    private readonly IDeviceManager _deviceManager;
    private readonly RemoteHlsSessions _hlsSessions;
    private readonly TrustedLanHlsAccess _lanAccess;

    public PlaybackProbeActionFilter(
        ILogger<PlaybackProbeActionFilter> logger,
        ILibraryManager libraryManager,
        IUserManager userManager,
        RemoteItemResolver resolver,
        IDeviceManager deviceManager,
        RemoteHlsSessions hlsSessions, TrustedLanHlsAccess lanAccess)
    {
        _logger = logger;
        _libraryManager = libraryManager;
        _userManager = userManager;
        _resolver = resolver;
        _deviceManager = deviceManager;
        _hlsSessions = hlsSessions;
        _lanAccess = lanAccess;
    }

    public async Task OnActionExecutionAsync(
        ActionExecutingContext context,
        ActionExecutionDelegate next)
    {
        var configuration = Plugin.Instance?.Configuration;
        if (configuration is null
            || context.ActionDescriptor is not ControllerActionDescriptor action)
        {
            await next().ConfigureAwait(false);
            return;
        }

        if (IsNativeStopAction(action))
        {
            var stop = GetRemoteStopRequest(context, action);
            await ExecuteNativeStopAsync(next, () => stop is { } request
                ? _hlsSessions.StopAsync(request.SessionId, request.UserId, request.ItemId)
                : Task.CompletedTask).ConfigureAwait(false);
            return;
        }

        var isPlaybackInfo = action.ControllerName == "MediaInfo"
            && action.ActionName is ("GetPlaybackInfo" or "GetPostedPlaybackInfo");
        var isMediaDelivery = IsMediaDeliveryAction(action);
        if ((!isPlaybackInfo && !isMediaDelivery)
            || !TryGetTargetItemId(context.ActionArguments, action, out var itemId))
        {
            await next().ConfigureAwait(false);
            return;
        }

        var nativeItem = _libraryManager.GetItemById(itemId);
        var protectedMirror = RemoteItemResolver.IsAdaptiveMirror(nativeItem?.Path, configuration, includeProtectedDirect: true);
        if (isMediaDelivery
            && (protectedMirror
                || (TryGetMediaSourceId(context, out var sourceId)
                    && RemoteItemResolver.IsAdaptiveMirror(_libraryManager.GetItemById(sourceId)?.Path, configuration, includeProtectedDirect: true))))
        {
            context.Result = new StatusCodeResult(503);
            return;
        }

        if (!isPlaybackInfo)
        {
            await next().ConfigureAwait(false);
            return;
        }

        var resolution = await _resolver.ResolveAsync(
            nativeItem?.Path, configuration, context.HttpContext.RequestAborted).ConfigureAwait(false);
        if (!protectedMirror && resolution.Status == RemoteItemResolutionStatus.NotManaged
            && !ExternalHlsExperiment.IsEnabled)
        {
            await next().ConfigureAwait(false);
            return;
        }

        var principal = context.HttpContext.User;
        if (!NativePlaybackIdentity.TryGetAuthenticatedUserId(principal, out var authenticatedUserId))
        {
            context.Result = new UnauthorizedResult();
            return;
        }

        if (!context.ModelState.IsValid)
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

        context.ActionArguments.TryGetValue("playbackInfoDto", out var dto);
        if (dto is not null)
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
        if (!protectedMirror && ExternalHlsExperiment.IsTarget(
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

        if (resolution is { Status: RemoteItemResolutionStatus.Resolved, Instance: { PlaybackMode: "Direct", ProtectDirectBandwidth: true } direct })
        {
            try
            {
                var preferences = action.ActionName == "GetPostedPlaybackInfo"
                    ? BuildPostedRequest(context, dto)
                    : (JsonElement?)null;
                var response = ProtectedDirectPlayback.Build(itemId, item.RunTimeTicks,
                    direct.DirectMediaUrlTemplate, resolution.Mapping!, preferences);
                context.Result = response is null
                    ? PlaybackProblem(422, "Protected Direct needs a supported file extension and a client that can play the external URL without server-side track conversion.")
                    : new OkObjectResult(response);
            }
            catch (ArgumentException)
            {
                context.Result = PlaybackProblem(422, "The Direct URL or playback preferences are invalid.");
            }

            return;
        }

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

                context.Result = await NegotiateAsync(context, action, dto, resolution, itemId, authenticatedUserId).ConfigureAwait(false);
                return;

            case RemotePlaybackDecision.InvalidConfiguration:
            default:

                context.Result = new StatusCodeResult(500);
                return;
        }
    }

    private async Task<IActionResult> NegotiateAsync(
        ActionExecutingContext context, ControllerActionDescriptor action, object? dto, RemoteItemResolution resolution, Guid itemId, Guid authenticatedUserId)
    {
        var cancellationToken = context.HttpContext.RequestAborted;
        try
        {
            var request = action.ActionName == "GetPlaybackInfo"
                ? (JsonElement?)null
                : BuildPostedRequest(context, dto);
            if (resolution.Instance!.AllowRemoteAccountTokenDelivery)
            {
                context.HttpContext.Response.Headers.CacheControl = "private, no-store";
                context.HttpContext.Response.Headers["Referrer-Policy"] = "no-referrer";
                var playback = await RemoteAdaptiveNegotiator.NegotiateWebAsync(
                    resolution.Instance, resolution.Mapping!, itemId, request, cancellationToken,
                    publishHls: delivery => PublishHls(context.HttpContext, authenticatedUserId, itemId,
                        resolution.Instance, delivery)).ConfigureAwait(false);
                // Record only the selected transport class. Media paths and headers can
                // contain reusable remote account tokens and must never be logged.
                var selectedSource = playback?.MediaSources?.FirstOrDefault();
                var selectedTransport = selectedSource is null
                    ? "unavailable"
                    : selectedSource.Name == "Remote HLS (Android)"
                        ? "android-remote-hls"
                        : selectedSource.SupportsDirectPlay && selectedSource.Protocol == MediaProtocol.Http
                            ? "http-direct"
                        : selectedSource.TranscodingSubProtocol == Jellyfin.Data.Enums.MediaStreamProtocol.hls
                            ? "remote-hls"
                            : "other";
                _logger.LogInformation(
                    "[J2J-PLAYBACK-DIAG] Negotiated transport={Transport}; sourceCount={Count}; action={Action}.",
                    selectedTransport, playback?.MediaSources?.Count ?? 0, action.ActionName);
                return playback is null
                    ? PlaybackProblem(422, "Remote web playback requires a client profile and a compatible remote Direct Play or enabled HLS source.")
                    : new OkObjectResult(playback);
            }

            var method = await RemoteAdaptiveNegotiator.NegotiateAsync(
                resolution.Instance!, resolution.Mapping!, request, cancellationToken).ConfigureAwait(false);
            return PlaybackProblem(503, method == RemotePlaybackMethod.Unavailable
                ? "The remote server returned no compatible playback source."
                : "The remote server cannot issue media-only authorization for direct playback.");
        }
        catch (ArgumentException)
        {
            return PlaybackProblem(400, "Invalid remote playback preferences.");
        }
        catch (InvalidOperationException)
        {
            return PlaybackProblem(503, "RemoteAdaptive server configuration is invalid.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return PlaybackProblem(504, "Remote playback negotiation timed out.");
        }
        catch (HttpRequestException ex) when (ex.StatusCode is System.Net.HttpStatusCode.Forbidden
            or System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.NotFound)
        {
            return PlaybackProblem(403, "The remote account could not access the media.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException)
        {
            return PlaybackProblem(502, "Remote playback negotiation failed.");
        }
    }

    private PlaybackInfoResponse? PublishHls(HttpContext context, Guid userId, Guid itemId,
        SourceInstance source, RemoteHlsDelivery delivery)
    {
        // Jellyfin's trusted proxy middleware normalizes the scheme before MVC runs.
        var lanPeer = context.Request.IsHttps ? null : _lanAccess.GetPeer(context, source);
        if (!context.Request.IsHttps && lanPeer is null)
        {
            return null;
        }

        var entry = _hlsSessions.Create(userId, itemId, source.Id, delivery, lanPeer);
        if (entry is null)
        {
            return null;
        }

        var path = RemoteHlsController.RouteFor(entry.Id);
        context.Response.Cookies.Append(RemoteHlsController.CookieName, entry.Cookie, new CookieOptions
        {
            HttpOnly = true,
            Secure = lanPeer is null,
            SameSite = SameSiteMode.Strict,
            Path = context.Request.PathBase + path,
            Expires = lanPeer is null ? DateTimeOffset.UtcNow.AddHours(8) : DateTimeOffset.UtcNow.AddMinutes(15)
        });
        delivery.Source.Id = itemId.ToString("N");
        delivery.Source.TranscodingUrl = QueryHelpers.AddQueryString(path, "PlaySessionId", entry.Id.ToString("N"));
        return new PlaybackInfoResponse { PlaySessionId = entry.Id.ToString("N"), MediaSources = [delivery.Source] };
    }

    private static bool IsNativeStopAction(ControllerActionDescriptor action)
        => (action.ControllerName == "Playstate" && action.ActionName == "ReportPlaybackStopped")
            || (action.ControllerName == "HlsSegment" && action.ActionName == "StopEncodingProcess");

    internal static async Task ExecuteNativeStopAsync(ActionExecutionDelegate next, Func<Task> cleanup)
    {
        try
        {
            await next().ConfigureAwait(false);
        }
        finally
        {
            // The native action owns its result. Cleanup is authorized independently by the stored session.
            await cleanup().ConfigureAwait(false);
        }
    }

    private static (Guid SessionId, Guid UserId, Guid? ItemId)? GetRemoteStopRequest(
        ActionExecutingContext context, ControllerActionDescriptor action)
    {
        if (!NativePlaybackIdentity.TryGetAuthenticatedUserId(context.HttpContext.User, out var userId))
        {
            return null;
        }

        if (action.ControllerName == "Playstate")
        {
            return context.ActionArguments.TryGetValue("playbackStopInfo", out var body)
                && body is PlaybackStopInfo report && report.ItemId != Guid.Empty
                && Guid.TryParse(report.PlaySessionId, out var id) && id != Guid.Empty
                    ? (id, userId, report.ItemId) : null;
        }

        return TryGetItemId(context.ActionArguments, "playSessionId", out var queryId)
            ? (queryId, userId, null) : null;
    }

    private JsonElement BuildPostedRequest(ActionExecutingContext context, object? dto)
    {
        var body = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        if (dto is not null)
        {
            foreach (var property in JsonSerializer.SerializeToElement(dto).EnumerateObject())
            {
                body.Add(property.Name, property.Value);
            }
        }
        foreach (var (name, value) in context.ActionArguments)
        {
            if (value is int or long or bool)
            {
                // The native 10.11 controller gives bound query parameters precedence over the DTO.
                body[name] = JsonSerializer.SerializeToElement(value);
            }
        }

        if (!body.TryGetValue("DeviceProfile", out var profile) || profile.ValueKind == JsonValueKind.Null)
        {
            var deviceId = context.HttpContext.User.FindFirst("Jellyfin-DeviceId")?.Value;
            var savedProfile = _deviceManager.GetCapabilities(deviceId)?.DeviceProfile;
            if (savedProfile is not null)
            {
                body["DeviceProfile"] = JsonSerializer.SerializeToElement(savedProfile);
            }
        }

        return RemotePlaybackRequestBuilder.Build(JsonSerializer.SerializeToElement(body));
    }

    private static ObjectResult PlaybackProblem(int status, string title)
        => new(new ProblemDetails { Status = status, Title = title }) { StatusCode = status };

    internal static bool TryGetTargetItemId(
        IDictionary<string, object?> arguments, ControllerActionDescriptor action, out Guid id)
        => TryGetItemId(arguments, "itemId", out id)
            || (action.ControllerName == "Subtitle" && TryGetItemId(arguments, "routeItemId", out id));

    private static bool TryGetItemId(IDictionary<string, object?> arguments, string name, out Guid id)
    {
        id = default;
        if (arguments.TryGetValue(name, out var value))
        {
            if (value is Guid guid)
            {
                id = guid;
            }
            else if (value is string text)
            {
                Guid.TryParse(text, out id);
            }
        }

        return id != Guid.Empty;
    }

    private static bool TryGetMediaSourceId(ActionExecutingContext context, out Guid id)
    {
        if (context.ActionArguments.TryGetValue("params", out var value) && value is string compact)
        {
            // Jellyfin's legacy compact streaming parameters can override the bound source ID.
            var parts = compact.Split(';', 4);
            if (parts.Length > 2 && !string.IsNullOrWhiteSpace(parts[2]))
            {
                return Guid.TryParse(parts[2], out id) && id != Guid.Empty;
            }
        }

        return TryGetItemId(context.ActionArguments, "mediaSourceId", out id)
            || TryGetItemId(context.ActionArguments, "routeMediaSourceId", out id);
    }

    internal static bool IsMediaDeliveryAction(ControllerActionDescriptor action)
        => action.ControllerName switch
        {
            "Videos" => action.ActionName is "GetVideoStream" or "GetVideoStreamByContainer",
            "Audio" => action.ActionName is "GetAudioStream" or "GetAudioStreamByContainer",
            "UniversalAudio" => action.ActionName == "GetUniversalAudioStream",
            "DynamicHls" => true,
            "HlsSegment" => action.ActionName is "GetHlsAudioSegmentLegacy" or "GetHlsPlaylistLegacy" or "GetHlsVideoSegmentLegacy",
            "Library" => action.ActionName is "GetFile" or "GetDownload",
            "Subtitle" => action.ActionName is "GetSubtitle" or "GetSubtitleWithTicks" or "GetSubtitlePlaylist",
            _ => false
        };
}
