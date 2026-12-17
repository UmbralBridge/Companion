using UmbralBridge.Companion.PowerService;
using UmbralBridge.Companion.PrivateAccess;

namespace UmbralBridge.Companion.Tests;

public class MachinePowerTests
{
    private const string Code = "0123456789abcdef0123456789abcdef";

    [Theory]
    [InlineData("https://ha.example.org")]
    [InlineData("https://192.168.1.3:8123")]
    [InlineData("https://[::1]:8123")]
    public void SetupPasteSplitsOnlyThePhysicalCodeAndOrigin(string address)
    {
        var parsed = PowerSetup.ParseSetupData($"HA-POWER-1 {address} {Code}");
        Assert.True(parsed.HasValue);
        Assert.Equal((address, Code), parsed.Value);
    }

    [Theory]
    [InlineData("http://ha.example")]
    [InlineData("https://user:pass@ha.example")]
    [InlineData("https://ha.example/path")]
    [InlineData("https://ha.example?code=abc")]
    [InlineData("https://ha.example#token")]
    [InlineData("https://ha.example other")]
    [InlineData("https://ha.example\n")]
    [InlineData("https://ha.example/../")]
    public void SetupPasteRejectsUnsafeOrigins(string address) =>
        Assert.Null(PowerSetup.ParseSetupData($"HA-POWER-1 {address} {Code}"));

    [Fact]
    public void SetupPasteRequiresExactTypeAndSingleUseCode()
    {
        Assert.Null(PowerSetup.ParseSetupData(Code));
        Assert.Null(PowerSetup.ParseSetupData($"HA-SESSION-1 https://ha.example {Code}"));
        Assert.Null(PowerSetup.ParseSetupData($"HA-POWER-1 https://ha.example {Code}{Code}"));
        Assert.Null(PowerSetup.ParseSetupData($"HA-POWER-1 https://ha.example {Code} extra"));
        Assert.Null(PowerSetup.ParseSetupData("HA-POWER-1 https://ha.example " + new string('z', 32)));
    }

    [Theory]
    [InlineData(0x2008u, "shutdown")]
    [InlineData(0x8000002Bu, "shutdown")]
    [InlineData(0x2208u, "shutdown")]
    [InlineData(0x8000022Bu, "shutdown")]
    [InlineData(0x2004u, "restart")]
    [InlineData(0x80000027u, "restart")]
    [InlineData(0u, null)]
    [InlineData(0xFFFFFFFFu, null)]
    [InlineData(0x200Cu, null)]
    [InlineData(0x220Cu, null)]
    public void AcceptOnlyObservedWininitRequests(uint flags, string? request) =>
        Assert.Equal(request, PowerTrace.Decode(flags));

    [Theory]
    [InlineData("shutdown", "suspend")]
    [InlineData("shutdown", "unknown")]
    [InlineData("restart", "unknown")]
    public void SpecificIntentSurvivesGenericNotificationButExpires(string request, string next)
    {
        var intent = new PowerIntent();
        Assert.Equal("awake", intent.Current(0));
        intent.Change(request, 100);
        intent.Change(next, 4100);
        Assert.Equal(request, intent.Current(5000));
        Assert.Equal("awake", intent.Current(15100));
    }

    [Fact]
    public void OnlySendWindowsUptimeToACapableServer()
    {
        var legacy = System.Text.Json.JsonSerializer.SerializeToElement(PrivateClient.PowerReport("awake", false, 12345));
        Assert.Equal(2, legacy.EnumerateObject().Count());
        var current = System.Text.Json.JsonSerializer.SerializeToElement(PrivateClient.PowerReport("awake", true, 12345));
        Assert.Equal(12, current.GetProperty("uptime_seconds").GetInt64());
        Assert.Equal(3, current.EnumerateObject().Count());
    }

    [Fact]
    public void ResumeClearsHybridIntentImmediately()
    {
        var intent = new PowerIntent();
        intent.Change("shutdown", 100);
        intent.Change("suspend", 700);
        intent.Change("awake", 2000);
        Assert.Equal("awake", intent.Current(2000));
        intent.Change("suspend", 3000);
        Assert.Equal("suspend", intent.Current(3000));
    }

    [Theory]
    [InlineData("--power-service")]
    [InlineData("--pair-power")]
    [InlineData("--stop-power")]
    [InlineData("--remove-power")]
    public void ServiceModesAreNotPrivateSessionLaunches(string arg) =>
        Assert.False(Program.IsPrivateLaunch([arg]));
}
