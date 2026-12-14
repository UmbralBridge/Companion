namespace HASS.Agent.Companion.Tests;

public class PrivateStartupTests
{
    [Fact]
    public void NormalAndLegacyShortcutsRunThePrivateClient()
    {
        Assert.True(Program.IsPrivateLaunch([]));
        Assert.True(Program.IsPrivateLaunch(["--private"]));
        Assert.True(Program.IsPrivateLaunch(["--open-window", "--await-exit", "--quiet"]));
    }

    [Theory]
    [InlineData("--service")]
    [InlineData("--start-service")]
    [InlineData("--install-service")]
    [InlineData("--kiosk-start")]
    [InlineData("--kiosk")]
    [InlineData("--approve-service-commands")]
    [InlineData("--mqtt")]
    public void CannotStartPublicTransports(string arg)
    {
        Assert.False(Program.IsPrivateLaunch([arg]));
        Assert.False(Program.IsMaintenance([arg, "on"]));
        Assert.False(Program.IsPrivateLaunch(["--private", arg]));
    }

    [Fact]
    public void InstallerCanStillCleanUp()
    {
        Assert.True(Program.IsMaintenance(["--kiosk", "off", "--quiet"]));
        Assert.True(Program.IsMaintenance(["--uninstall-service", "--quiet"]));
        Assert.True(Program.IsMaintenance(["--settings-access", "keep", "--quiet"]));
    }
}
