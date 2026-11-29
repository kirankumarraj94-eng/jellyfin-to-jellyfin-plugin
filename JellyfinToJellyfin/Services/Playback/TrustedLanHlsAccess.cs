using System.Net;
using JellyfinToJellyfin.Configuration;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace JellyfinToJellyfin.Services.Playback;

internal sealed record LanHlsPeer(IPAddress Address, HostString Host);

internal sealed record HlsConnectionSnapshot(IPAddress? Peer, bool HasForwardingHeaders);

internal sealed class HlsConnectionCapture : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use((context, following) =>
        {
            context.Features.Set(new HlsConnectionSnapshot(context.Connection.RemoteIpAddress,
                TrustedLanHlsAccess.HasForwardingHeaders(context)));
            return following(context);
        });
        next(app);
    };
}

public sealed class TrustedLanHlsAccess(IServerConfigurationManager configuration)
{
    internal LanHlsPeer? GetPeer(HttpContext context, SourceInstance source)
        => source.AllowRemoteHlsOnTrustedLanHttp
            ? EvaluateHttpPeer(context, source, configuration.GetNetworkConfiguration().KnownProxies)
            : null;

    internal static bool HasForwardingHeaders(HttpContext context)
        => context.Request.Headers.Keys.Any(name =>
            name.StartsWith("X-Forwarded-", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("X-Original-", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Forwarded", StringComparison.OrdinalIgnoreCase)
            || name.Equals("CF-Connecting-IP", StringComparison.OrdinalIgnoreCase)
            || name.Equals("CF-Visitor", StringComparison.OrdinalIgnoreCase)
            || name.Equals("True-Client-IP", StringComparison.OrdinalIgnoreCase)
            || name.Equals("X-Real-IP", StringComparison.OrdinalIgnoreCase));

    internal static LanHlsPeer? EvaluateHttpPeer(HttpContext context, SourceInstance source, IEnumerable<string> proxies)
    {
        if (!source.AllowRemoteHlsOnTrustedLanHttp
            || !string.Equals(context.Request.Scheme, "http", StringComparison.OrdinalIgnoreCase)
            || context.Features.Get<HlsConnectionSnapshot>() is not { HasForwardingHeaders: false, Peer: { } rawPeer }
            || HasForwardingHeaders(context)
            || context.Connection.RemoteIpAddress is not { } effectivePeer
            || !Normalize(rawPeer).Equals(Normalize(effectivePeer))
            || !IPAddress.TryParse(context.Request.Host.Host, out var host)
            || !IsPrivateV4(host)
            || context.Connection.LocalIpAddress is not { } listener
            || !host.Equals(Normalize(listener))
            || (context.Request.Host.Port ?? 80) != context.Connection.LocalPort
            || !TryParseSubnets(source.TrustedLanHttpSubnets, out var subnets))
        {
            return null;
        }

        var peer = Normalize(rawPeer);
        if (peer.Equals(host) || IsKnownProxy(peer, proxies)
            || !subnets.Any(subnet => subnet.Contains(peer) && subnet.Contains(host)))
        {
            return null;
        }

        return new LanHlsPeer(peer, context.Request.Host);
    }

    internal static bool TryParseSubnets(string? value, out List<IPNetwork> subnets)
    {
        subnets = [];
        foreach (var entry in (value ?? "").Split(',', StringSplitOptions.TrimEntries))
        {
            if (!IPNetwork.TryParse(entry, out var subnet) || !IsPrivateV4(subnet.BaseAddress))
            {
                return false;
            }

            var bytes = subnet.BaseAddress.GetAddressBytes();
            if (subnet.PrefixLength < (bytes[0] == 10 ? 8 : bytes[0] == 172 ? 12 : 16))
            {
                return false;
            }

            subnets.Add(subnet);
        }

        return subnets.Count > 0;
    }

    private static bool IsKnownProxy(IPAddress peer, IEnumerable<string> proxies)
    {
        foreach (var configured in proxies)
        {
            var value = configured.Trim();
            if (IPAddress.TryParse(value, out var address))
            {
                if (peer.Equals(Normalize(address)))
                {
                    return true;
                }
            }
            else if (IPNetwork.TryParse(value, out var network))
            {
                if (network.Contains(peer) || network.Contains(peer.MapToIPv6()))
                {
                    return true;
                }
            }
            else
            {
                // Hostname-based proxy entries cannot be classified safely here.
                return true;
            }
        }

        return false;
    }

    private static IPAddress Normalize(IPAddress address)
        => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

    private static bool IsPrivateV4(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return bytes.Length == 4 && (bytes[0] == 10
            || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
            || (bytes[0] == 192 && bytes[1] == 168));
    }
}
