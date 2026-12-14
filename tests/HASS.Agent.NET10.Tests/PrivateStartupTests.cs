using System.Net.WebSockets;
using System.Security.Authentication;
using HASS.Agent.Companion.PrivateAccess;
using HASS.Agent.Companion.Runtime;

namespace HASS.Agent.Companion.Tests;

public class PrivateStartupTests
{
    [Fact]
    public void StartupAndSavedReconnectStayInTrayUnlessExplicitlyOpened()
    {
        Assert.True(PrivateForm.StartInTray(true, false, false));
        Assert.True(PrivateForm.StartInTray(false, true, false));
        Assert.False(PrivateForm.StartInTray(false, false, false));
        Assert.False(PrivateForm.StartInTray(true, true, true));
    }

    [Fact]
    public void OnlyWindowCloseHidesTheClient()
    {
        foreach (var reason in Enum.GetValues<System.Windows.Forms.CloseReason>())
        {
            Assert.Equal(reason == System.Windows.Forms.CloseReason.UserClosing, PrivateForm.HideOnClose(reason, false));
            Assert.False(PrivateForm.HideOnClose(reason, true));
        }
    }

    [Fact]
    public void NormalAndLegacyShortcutsRunThePrivateClient()
    {
        Assert.True(Program.IsPrivateLaunch([]));
        Assert.True(Program.IsPrivateLaunch(["--private-login"]));
        Assert.True(Program.IsPrivateLaunch(["--private"]));
        Assert.True(Program.IsPrivateLaunch(["--open-window", "--await-exit", "--quiet"]));
    }

    [Fact]
    public void RecognizesOnlyThisExecutableAndSupportedLoginCommands()
    {
        var current = $"\"{Environment.ProcessPath}\"";
        Assert.True(StartupManager.MatchesRunValue(current));
        Assert.True(StartupManager.MatchesRunValue(current + " --private-login"));
        Assert.False(StartupManager.MatchesRunValue(current + " --service"));
        Assert.False(StartupManager.MatchesRunValue("\"C:\\other.exe\" --private-login"));
    }

    [Fact]
    public void RetryOnlyTransientFailuresForKnownConnections()
    {
        var offline = new WebSocketException();
        Assert.True(PrivateClient.CanRetry(offline, true, false, false));
        Assert.True(PrivateClient.CanRetry(new TaskCanceledException(), true, false, false));
        Assert.False(PrivateClient.CanRetry(offline, false, false, false));
        Assert.False(PrivateClient.CanRetry(offline, true, true, false));
        Assert.False(PrivateClient.CanRetry(offline, true, false, true));
        Assert.False(PrivateClient.CanRetry(new InvalidDataException(), true, false, false));
        Assert.False(PrivateClient.CanRetry(new InvalidOperationException(), true, false, false));
        Assert.False(PrivateClient.CanRetry(new WebSocketException("TLS", new AuthenticationException()), true, false, false));
        Assert.False(PrivateClient.CanRetry(new WebSocketException("Denied",
            new HttpRequestException(null, null, System.Net.HttpStatusCode.Forbidden)), true, false, false));
        Assert.Equal(4, PrivateClient.NextDelay(2));
        Assert.Equal(30, PrivateClient.NextDelay(16));
        Assert.Equal(30, PrivateClient.NextDelay(30));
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
