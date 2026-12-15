using HASS.Agent.Companion.PowerService;

namespace HASS.Agent.Companion.Tests;

public class MachinePowerTests
{
    [Theory]
    [InlineData(0x2208u, "shutdown")]
    [InlineData(0x8000022Bu, "shutdown")]
    [InlineData(0x2004u, "restart")]
    [InlineData(0x80000027u, "restart")]
    [InlineData(0u, null)]
    [InlineData(0xFFFFFFFFu, null)]
    [InlineData(0x220Cu, null)]
    public void AcceptOnlyObservedWininitRequests(uint flags, string? request) =>
        Assert.Equal(request, PowerTrace.Decode(flags));

    [Theory]
    [InlineData("shutdown", "suspend")]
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
