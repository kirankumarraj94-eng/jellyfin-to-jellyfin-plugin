using System.Text.Json;
using System.Xml.Serialization;
using JellyfinToJellyfin.Configuration;

namespace JellyfinToJellyfin.Tests;

public sealed class PlaybackModeConfigurationTests
{
    [Theory]
    [InlineData("", "Proxy")]
    [InlineData("<PlaybackMode>Proxy</PlaybackMode>", "Proxy")]
    [InlineData("<PlaybackMode>Direct</PlaybackMode>", "Direct")]
    [InlineData("<PlaybackMode>RemoteAdaptive</PlaybackMode>", "RemoteAdaptive")]
    public void OlderXmlPreservesModesAndDefaultsOptionsOff(string legacyMode, string expected)
    {
        var serializer = new XmlSerializer(typeof(SourceInstance));
        using var input = new StringReader($"<SourceInstance>{legacyMode}</SourceInstance>");
        var settings = Assert.IsType<SourceInstance>(serializer.Deserialize(input));

        Assert.Equal(expected, settings.PlaybackMode);
        Assert.False(settings.RequireProxyLink);
        Assert.False(settings.ProtectDirectBandwidth);
        Assert.False(settings.AllowRemoteAccountTokenDelivery);
        Assert.False(settings.EnableRemoteHls);
        Assert.False(settings.AllowRemoteHlsOnTrustedLanHttp);
        Assert.Empty(settings.TrustedLanHttpSubnets);
    }

    [Fact]
    public void JsonRoundTripPreservesOptionsForInactiveModes()
    {
        const string payload = """
            {"PlaybackMode":"Proxy","RequireProxyLink":true,
             "DirectMediaUrlTemplate":"https://media.example.com/{itemId}","ProtectDirectBandwidth":true,
             "AllowRemoteAccountTokenDelivery":true,"EnableRemoteHls":true,
             "AllowRemoteHlsOnTrustedLanHttp":true,"TrustedLanHttpSubnets":"192.168.50.0/24"}
            """;
        var settings = JsonSerializer.Deserialize<SourceInstance>(payload)!;
        foreach (var mode in new[] { "Direct", "RemoteAdaptive", "Proxy" })
        {
            settings.PlaybackMode = mode;
            settings = JsonSerializer.Deserialize<SourceInstance>(JsonSerializer.Serialize(settings))!;
            Assert.Equal(mode, settings.PlaybackMode);
            Assert.True(settings.RequireProxyLink);
            Assert.True(settings.ProtectDirectBandwidth);
            Assert.Equal("https://media.example.com/{itemId}", settings.DirectMediaUrlTemplate);
            Assert.True(settings.AllowRemoteAccountTokenDelivery);
            Assert.True(settings.EnableRemoteHls);
            Assert.True(settings.AllowRemoteHlsOnTrustedLanHttp);
            Assert.Equal("192.168.50.0/24", settings.TrustedLanHttpSubnets);
        }
    }
}
