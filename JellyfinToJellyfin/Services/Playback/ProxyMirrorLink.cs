using System.Security.Cryptography;
using System.Text;

namespace JellyfinToJellyfin.Services.Playback;

internal static class ProxyMirrorLink
{
    internal static string BuildQuery(string? key, string instanceId, string itemId, string kind)
        => string.IsNullOrEmpty(key) ? string.Empty : "&j2jLink=" + Convert.ToHexString(Sign(key, instanceId, itemId, kind));

    internal static bool IsValid(string key, string instanceId, string itemId, string kind, string supplied)
        => key.Length == 64 && supplied.Length == 64
            && CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(supplied),
                Encoding.ASCII.GetBytes(Convert.ToHexString(Sign(key, instanceId, itemId, kind))));

    private static byte[] Sign(string key, string instanceId, string itemId, string kind)
        => HMACSHA256.HashData(Encoding.ASCII.GetBytes(key), Encoding.UTF8.GetBytes($"{instanceId}\n{itemId}\n{kind}"));
}
