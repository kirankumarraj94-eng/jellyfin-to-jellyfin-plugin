using System.Net;
using JellyfinToJellyfin.Configuration;
using JellyfinToJellyfin.Services.Playback;
using MediaBrowser.Model.Dto;
using Microsoft.AspNetCore.Http;

namespace JellyfinToJellyfin.Tests;

public sealed class TrustedLanHlsAccessTests
{
    [Fact]
    public void DirectPrivatePeerRequiresExplicitSourceOptInAndSubnet()
    {
        var context = Request();
        var source = new SourceInstance();
        Assert.Null(TrustedLanHlsAccess.EvaluateHttpPeer(context, source, []));
        source.AllowRemoteHlsOnTrustedLanHttp = true;
        Assert.Null(TrustedLanHlsAccess.EvaluateHttpPeer(context, source, []));
        source.TrustedLanHttpSubnets = "192.168.51.0/24, 192.168.50.0/24";
        Assert.NotNull(TrustedLanHlsAccess.EvaluateHttpPeer(context, source, []));
        Assert.Null(TrustedLanHlsAccess.EvaluateHttpPeer(Request(peer: "192.168.51.5"), source, []));
    }

    [Theory]
    [InlineData("1.2.3.4", "192.168.50.145:8096")]
    [InlineData("192.168.50.10", "public.example:8096")]
    [InlineData("192.168.50.10", "192.168.51.145:8096")]
    [InlineData("192.168.50.145", "192.168.50.145:8096")]
    public void RejectsPublicPeersPublicHostsAndUnlistedHosts(string peer, string host)
        => Assert.Null(TrustedLanHlsAccess.EvaluateHttpPeer(Request(peer, host), Source(), []));

    [Theory]
    [InlineData("Forwarded")]
    [InlineData("X-Forwarded-Proto")]
    [InlineData("X-Forwarded-For")]
    [InlineData("X-Original-For")]
    [InlineData("CF-Connecting-IP")]
    public void ForwardingHeadersCannotTurnAnHttpRequestIntoALanSession(string header)
    {
        var context = Request();
        context.Request.Headers[header] = "https";
        Assert.Null(TrustedLanHlsAccess.EvaluateHttpPeer(context, Source(), []));
        context.Request.Headers.Clear();
        context.Features.Set(new HlsConnectionSnapshot(context.Connection.RemoteIpAddress, true));
        Assert.Null(TrustedLanHlsAccess.EvaluateHttpPeer(context, Source(), []));
    }

    [Fact]
    public void RequiresUnmodifiedTransportPeerAndExcludesKnownProxies()
    {
        var context = Request();
        Assert.Null(TrustedLanHlsAccess.EvaluateHttpPeer(context, Source(), ["192.168.50.10"]));
        Assert.Null(TrustedLanHlsAccess.EvaluateHttpPeer(context, Source(), ["192.168.50.0/25"]));
        Assert.Null(TrustedLanHlsAccess.EvaluateHttpPeer(context, Source(), ["unresolved-proxy.lan"]));
        context.Connection.RemoteIpAddress = IPAddress.Parse("192.168.50.20");
        Assert.Null(TrustedLanHlsAccess.EvaluateHttpPeer(context, Source(), []));
        context.Features.Set<HlsConnectionSnapshot>(null);
        Assert.Null(TrustedLanHlsAccess.EvaluateHttpPeer(context, Source(), []));
    }

    [Theory]
    [InlineData("0.0.0.0/0")]
    [InlineData("8.8.8.0/24")]
    [InlineData("192.168.0.0/15")]
    [InlineData("127.0.0.0/8")]
    [InlineData("192.168.50.0/24,invalid")]
    public void RejectsPublicAndInvalidSubnets(string cidrs)
        => Assert.False(TrustedLanHlsAccess.TryParseSubnets(cidrs, out _));

    [Fact]
    public void RejectsRewrittenAuthorityAndMappedListenerPorts()
    {
        var context = Request();
        context.Connection.LocalIpAddress = IPAddress.Parse("192.168.50.146");
        Assert.Null(TrustedLanHlsAccess.EvaluateHttpPeer(context, Source(), []));
        context.Connection.LocalIpAddress = IPAddress.Parse("192.168.50.145");
        context.Connection.LocalPort = 8097;
        Assert.Null(TrustedLanHlsAccess.EvaluateHttpPeer(context, Source(), []));
    }

    [Fact]
    public void PublishedPortRequiresExactOptInAndVerifiedOriginalClient()
    {
        var context = Request(host: "192.168.50.145:18096");
        context.Connection.LocalIpAddress = IPAddress.Parse("172.22.0.3");
        context.Connection.LocalPort = 8096;
        var source = Source();
        IPNetwork? ListenerNetwork(IPAddress listener) => listener.Equals(IPAddress.Parse("172.22.0.3"))
            ? IPNetwork.Parse("172.22.0.0/16") : null;

        Assert.Null(TrustedLanHlsAccess.EvaluateHttpPeer(context, source, [], ListenerNetwork));
        source.TrustedLanHttpOrigins = "http://192.168.50.145:8096";
        Assert.Null(TrustedLanHlsAccess.EvaluateHttpPeer(context, source, [], ListenerNetwork));
        source.TrustedLanHttpOrigins = "http://192.168.50.145:18096";
        Assert.NotNull(TrustedLanHlsAccess.EvaluateHttpPeer(context, source, [], ListenerNetwork));
        Assert.Null(TrustedLanHlsAccess.EvaluateHttpPeer(context, source, [], _ => null));
        Assert.Null(TrustedLanHlsAccess.EvaluateHttpPeer(context, source, ["192.168.50.10"], ListenerNetwork));

        context.Request.Headers["X-Forwarded-For"] = "192.168.50.10";
        Assert.Null(TrustedLanHlsAccess.EvaluateHttpPeer(context, source, [], ListenerNetwork));
    }

    [Fact]
    public void PublishedPortRejectsBridgeGatewayEvenWithOverbroadClientSubnet()
    {
        var context = Request(peer: "172.22.0.1", host: "172.30.0.10:8096");
        context.Connection.LocalIpAddress = IPAddress.Parse("172.22.0.3");
        var source = Source();
        source.TrustedLanHttpSubnets = "172.16.0.0/12";
        source.TrustedLanHttpOrigins = "http://172.30.0.10:8096";
        Assert.Null(TrustedLanHlsAccess.EvaluateHttpPeer(context, source, [], _ => IPNetwork.Parse("172.22.0.0/16")));
    }

    [Theory]
    [InlineData("http://192.168.50.10:8096", true)]
    [InlineData("http://192.168.50.10, http://192.168.50.11:8096/", true)]
    [InlineData("https://192.168.50.10:8096", false)]
    [InlineData("http://jellyfin.example:8096", false)]
    [InlineData("http://203.0.113.10:8096", false)]
    [InlineData("http://192.168.50.10:8096/path", false)]
    [InlineData("http://192.168.50.10:8096?", false)]
    [InlineData("http://account@192.168.50.10:8096", false)]
    public void ParsesOnlyExplicitPrivateHttpOrigins(string value, bool accepted)
        => Assert.Equal(accepted, TrustedLanHlsAccess.TryParseOrigins(value, out _));

    [Fact]
    public async Task CookiesStayBoundToTheSessionTransportPeerAndOrigin()
    {
        var peer = TrustedLanHlsAccess.EvaluateHttpPeer(Request(), Source(), [])!;
        using var sessions = new RemoteHlsSessions(TimeProvider.System, (_, _) => Task.CompletedTask);
        var delivery = new RemoteHlsDelivery("https://remote.test", "https://remote.test", "fixture", "device",
            Guid.NewGuid().ToString(), Guid.NewGuid().ToString(), new MediaSourceInfo());
        var owner = Guid.NewGuid();
        var item = Guid.NewGuid();
        var lan = sessions.Create(owner, item, "source", delivery, peer)!;
        var tls = sessions.Create(owner, item, "source", delivery)!;
        Assert.True(tls.CanRedeem(true, null));
        Assert.False(tls.CanRedeem(false, peer));
        Assert.False(lan.CanRedeem(true, null));
        Assert.True(lan.CanRedeem(false, peer));
        Assert.False(lan.CanRedeem(false, peer with { Address = IPAddress.Parse("192.168.50.20") }));
        Assert.False(lan.CanRedeem(false, peer with { Host = new HostString("192.168.50.145", 8097) }));
        Assert.Null(sessions.Find(lan.Id, tls.Cookie));
        await sessions.StopAsync(lan.Id, Guid.NewGuid(), item);
        Assert.Same(lan, sessions.Find(lan.Id, lan.Cookie));
        await sessions.StopAsync(lan.Id, owner, item);
        Assert.Null(sessions.Find(lan.Id, lan.Cookie));
    }

    private static SourceInstance Source() => new()
    {
        AllowRemoteHlsOnTrustedLanHttp = true,
        TrustedLanHttpSubnets = "192.168.50.0/24"
    };

    private static DefaultHttpContext Request(string peer = "192.168.50.10", string host = "192.168.50.145:8096")
    {
        var context = new DefaultHttpContext();
        context.Request.Host = new HostString(host);
        context.Request.Scheme = "http";
        context.Connection.RemoteIpAddress = IPAddress.Parse(peer);
        context.Connection.LocalIpAddress = IPAddress.Parse("192.168.50.145");
        context.Connection.LocalPort = 8096;
        context.Features.Set(new HlsConnectionSnapshot(context.Connection.RemoteIpAddress, false));
        return context;
    }
}
