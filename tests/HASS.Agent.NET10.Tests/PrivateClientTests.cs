using HASS.Agent.Companion.PrivateAccess;

namespace HASS.Agent.Companion.Tests;

public class PrivateClientTests
{
    [Theory]
    [InlineData("https://ha.example", "wss://ha.example/api/websocket")]
    [InlineData("https://ha.example:8123/", "wss://ha.example:8123/api/websocket")]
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
