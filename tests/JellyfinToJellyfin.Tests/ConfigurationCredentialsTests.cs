using System.Text.Json;
using System.Xml.Serialization;
using JellyfinToJellyfin.Configuration;

namespace JellyfinToJellyfin.Tests;

public sealed class ConfigurationCredentialsTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PasswordIsWriteOnlyInJson(bool webDefaults)
    {
        var options = new JsonSerializerOptions(webDefaults ? JsonSerializerDefaults.Web : JsonSerializerDefaults.General);
        var supplied = JsonSerializer.Deserialize<SourceInstance>("""{"Username":"fixture-user","Password":"offline-fixture"}""", options)!;
        Assert.True(supplied.HasPasswordInput);
        Assert.True(supplied.HasUsernameInput);
        Assert.Equal("fixture-user", supplied.Username);
        Assert.Equal("offline-fixture", supplied.Password);

        using var json = JsonDocument.Parse(JsonSerializer.Serialize(supplied, options));
        Assert.DoesNotContain(json.RootElement.EnumerateObject(), property =>
            property.Name.Equals("password", StringComparison.OrdinalIgnoreCase)
            || property.Name.Equals("username", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ExistingXmlPasswordStillLoadsAndSaves()
    {
        var serializer = new XmlSerializer(typeof(SourceInstance));
        using var reader = new StringReader("<SourceInstance><Password>offline-fixture</Password></SourceInstance>");
        var instance = Assert.IsType<SourceInstance>(serializer.Deserialize(reader));
        Assert.Equal("offline-fixture", instance.Password);

        using var writer = new StringWriter();
        serializer.Serialize(writer, instance);
        Assert.Contains("<Password>offline-fixture</Password>", writer.ToString(), StringComparison.Ordinal);
    }
}
