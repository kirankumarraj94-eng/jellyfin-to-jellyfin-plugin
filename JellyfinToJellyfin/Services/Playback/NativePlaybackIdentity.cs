using System.Security.Claims;

namespace JellyfinToJellyfin.Services.Playback;

public static class NativePlaybackIdentity
{
    public const string UserIdClaim = "Jellyfin-UserId";

    public static bool TryGetAuthenticatedUserId(
        ClaimsPrincipal principal,
        out Guid userId)
    {
        userId = Guid.Empty;

        if (principal.Identity?.IsAuthenticated != true)
        {
            return false;
        }

        var claims = principal.Claims
            .Where(claim => string.Equals(
                claim.Type,
                UserIdClaim,
                StringComparison.OrdinalIgnoreCase))
            .ToArray();

        if (claims.Length != 1)
        {
            return false;
        }

        return Guid.TryParse(claims[0].Value, out userId)
            && userId != Guid.Empty;
    }

    public static bool TryResolveRequestedUser(
        Guid authenticatedUserId,
        Guid? queryUserId,
        Guid? bodyUserId,
        bool isAdministrator,
        out Guid effectiveUserId)
    {
        effectiveUserId = Guid.Empty;

        if (authenticatedUserId == Guid.Empty)
        {
            return false;
        }

        // Match native PlaybackInfo query precedence.
        var requestedUserId = queryUserId ?? bodyUserId;

        if (!requestedUserId.HasValue
            || requestedUserId.Value == Guid.Empty)
        {
            effectiveUserId = authenticatedUserId;
            return true;
        }

        if (requestedUserId.Value != authenticatedUserId
            && !isAdministrator)
        {
            return false;
        }

        effectiveUserId = requestedUserId.Value;
        return true;
    }
}
