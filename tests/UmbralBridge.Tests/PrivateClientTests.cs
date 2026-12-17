using UmbralBridge.Companion.PrivateAccess;

namespace UmbralBridge.Companion.Tests;

public class PrivateClientTests
{
    [Fact]
    public void DeviceHandshakeSeparatesPairingFromResume()
    {
        var code = new string('a', 32);
        var secret = new string('b', 64);
        var pair = System.Text.Json.JsonSerializer.SerializeToElement(PrivateClient.Hello("", code));
        Assert.Equal("pair", pair.GetProperty("type").GetString());
        Assert.Equal(code, pair.GetProperty("code").GetString());
        Assert.Equal(2, pair.EnumerateObject().Count());
        var resume = System.Text.Json.JsonSerializer.SerializeToElement(PrivateClient.Hello(secret, ""));
        Assert.Equal("resume", resume.GetProperty("type").GetString());
        Assert.Equal(secret, resume.GetProperty("credential").GetString());
        Assert.Equal(2, resume.EnumerateObject().Count());
        Assert.Throws<ArgumentException>(() => PrivateClient.Hello(secret, code));
        Assert.Throws<ArgumentException>(() => PrivateClient.Hello("legacy.ha.token", ""));
        Assert.Throws<ArgumentException>(() => PrivateClient.Hello("", ""));
    }

    [Theory]
    [InlineData("https://ha.example", "wss://ha.example/api/umbral_bridge/device")]
    [InlineData("https://ha.example:8123/", "wss://ha.example:8123/api/umbral_bridge/device")]
    public void Uses_secure_websocket(string address, string expected) =>
        Assert.Equal(expected, PrivateClient.Endpoint(address).AbsoluteUri);

    [Theory]
    [InlineData("http://ha.example")]
    [InlineData("https://user@ha.example")]
    [InlineData("https://ha.example/?code=123")]
    [InlineData("https://ha.example/other")]
    public void Rejects_ambiguous_or_unencrypted_addresses(string address) =>
        Assert.Throws<ArgumentException>(() => PrivateClient.Endpoint(address));
}
