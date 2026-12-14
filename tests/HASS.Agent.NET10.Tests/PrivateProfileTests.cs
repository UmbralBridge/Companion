using System.Security.Cryptography;
using System.Text;
using HASS.Agent.Companion.PrivateAccess;
using Microsoft.Win32;

namespace HASS.Agent.Companion.Tests;

public sealed class PrivateProfileTests : IDisposable
{
    private const string Server = "https://ha.example:8123";
    private static readonly string Token = new('a', 64);
    private readonly string _path = @"Software\HASS.Agent.NET10.Tests\" + Guid.NewGuid().ToString("N");

    [Fact]
    public void MainSettingsSurviveRestartAndLeaveLocalRulesAlone()
    {
        var profile = new PrivateProfile(_path);
        profile.SaveRules(PrivateRules.Default with { SendMedia = false });
        var next = new PrivateProfile.Settings(Server, "es", true, true, 12, false, true);
        var startup = false;
        profile.SaveSettings(next, false, enabled => startup = enabled);
        Assert.True(startup);
        var loaded = new PrivateProfile(_path);
        Assert.True(loaded.Remember);
        Assert.False(loaded.HasCredential);
        Assert.True(loaded.IncludeBetas);
        Assert.Equal(Server, loaded.SavedServer);
        Assert.Equal(new PrivateProfile.Preferences(12, false), loaded.ReadPreferences());
        Assert.False(loaded.ReadRules().SendMedia);
        using var key = Registry.CurrentUser.OpenSubKey(_path);
        Assert.Equal("es", key!.GetValue("Language"));
        Assert.Null(key.GetValue("Hold"));
        Assert.Null(key.GetValue("Code"));
    }

    [Fact]
    public void MainSettingsPreserveLegacyPairingAndRejectInvalidChangesBeforeStartup()
    {
        var profile = new PrivateProfile(_path);
        profile.SaveConnection(Server, Token);
        Assert.True(profile.Remember);
        var next = new PrivateProfile.Settings(Server, "en", true, true, 25, false, true);
        bool started = false;
        Assert.Throws<InvalidOperationException>(() => profile.SaveSettings(
            next with { Server = "https://other.example" }, false, value => started = value));
        Assert.False(started);
        Assert.Throws<IOException>(() => profile.SaveSettings(next, false, _ => throw new IOException()));
        Assert.Equal(new PrivateProfile.Preferences(), profile.ReadPreferences());
        profile.SaveSettings(next, false, value => started = value);
        Assert.True(started);
        Assert.Equal(Token, profile.TokenFor(Server));
        profile.SaveSettings(next with { Remember = false }, true, _ => throw new IOException());
        Assert.False(profile.Remember);
        Assert.Null(profile.TokenFor(Server));
        Assert.Equal(Server, profile.SavedServer);
    }

    [Fact]
    public void CanEnableBetaUpdatesWithoutPairingOrEnteringAnAddress()
    {
        var profile = new PrivateProfile(_path);
        profile.SaveSettings(new("https://", "es", false, false, 5, true, true), false, _ => throw new IOException());
        Assert.True(profile.IncludeBetas);
        Assert.Null(profile.SavedServer);
    }

    [Fact]
    public void BetaUpdatesAreOptInAndIndependentOfTheConnection()
    {
        var profile = new PrivateProfile(_path);
        Assert.False(profile.IncludeBetas);
        profile.IncludeBetas = true;
        profile.SaveServer(Server);
        profile.SavePreferences(12, false);
        profile.Forget();
        Assert.True(new PrivateProfile(_path).IncludeBetas);
        profile.IncludeBetas = false;
        Assert.False(new PrivateProfile(_path).IncludeBetas);
    }

    [Fact]
    public void UrlSurvivesRestartWithoutPairingOrAutoConnect()
    {
        new PrivateProfile(_path).SaveServer(Server);
        var loaded = new PrivateProfile(_path);
        Assert.Equal(Server, loaded.SavedServer);
        Assert.False(loaded.HasCredential);
        Assert.Null(loaded.TokenFor(Server));
        using var key = Registry.CurrentUser.OpenSubKey(_path);
        var bytes = Assert.IsType<byte[]>(key!.GetValue("ConnectionV2"));
        Assert.DoesNotContain(Server, Encoding.UTF8.GetString(bytes));
        Assert.Throws<ArgumentException>(() => loaded.SaveServer("http://example.org"));
        Assert.Equal(Server, loaded.SavedServer);
        loaded.Forget();
        Assert.Null(loaded.SavedServer);
    }

    [Fact]
    public void SavedAddressCannotTransferOrSilentlyDiscardAPairing()
    {
        var profile = new PrivateProfile(_path);
        profile.SaveServer(Server);
        profile.SaveConnection(Server, Token);
        profile.SaveServer(Server + "/");
        Assert.True(profile.HasCredential);
        Assert.Throws<InvalidOperationException>(() => profile.SaveServer("https://other.example"));
        Assert.Equal(Token, profile.TokenFor(Server));
        profile.ForgetCredential();
        Assert.False(profile.HasCredential);
        Assert.Equal(Server + "/", profile.SavedServer);
        Assert.Null(profile.TokenFor(Server));
        profile.SaveServer("https://other.example");
        Assert.Equal("https://other.example", profile.SavedServer);
    }

    [Fact]
    public void NeverLoadALegacyAccountTokenAsADeviceCredential()
    {
        using var key = Registry.CurrentUser.CreateSubKey(_path);
        key.SetValue("ConnectionV1", new byte[] { 1, 2 });
        var profile = new PrivateProfile(_path);
        Assert.Null(profile.TokenFor(Server));
        profile.SaveConnection(Server, Token);
        Assert.Null(key.GetValue("ConnectionV1"));
    }

    [Fact]
    public void SavedConnectionIsEncryptedAndBoundToTheExactOrigin()
    {
        var profile = new PrivateProfile(_path);
        Assert.Null(profile.SavedServer);
        profile.SaveConnection(Server, Token);
        var loaded = new PrivateProfile(_path);
        Assert.Equal(Server, loaded.SavedServer);
        Assert.Equal(Token, loaded.TokenFor(Server + "/"));
        Assert.Null(loaded.TokenFor("https://ha.example"));
        Assert.Null(loaded.TokenFor("https://other.example:8123"));
        Assert.Throws<ArgumentException>(() => loaded.TokenFor("http://ha.example:8123"));
        using var key = Registry.CurrentUser.OpenSubKey(_path);
        var blob = Assert.IsType<byte[]>(key!.GetValue("ConnectionV2"));
        Assert.DoesNotContain(Token, Encoding.UTF8.GetString(blob));
        Assert.DoesNotContain(Server, Encoding.UTF8.GetString(blob));
    }

    [Fact]
    public void ForgetKeepsPreferencesAndClearsTheCredential()
    {
        var profile = new PrivateProfile(_path);
        Assert.Equal(new PrivateProfile.Preferences(), profile.ReadPreferences());
        profile.SavePreferences(30, false, true);
        profile.SaveConnection(Server, Token);
        profile.Forget();
        profile.Forget();
        Assert.Null(profile.SavedServer);
        Assert.Null(profile.TokenFor(Server));
        Assert.Equal(new PrivateProfile.Preferences(30, false, true), new PrivateProfile(_path).ReadPreferences());
    }

    [Fact]
    public void InvalidConnectionCannotReplaceTheWorkingProfile()
    {
        var profile = new PrivateProfile(_path);
        profile.SaveConnection(Server, Token);
        Assert.Throws<ArgumentException>(() => profile.SaveConnection("http://example.org", "test"));
        Assert.Throws<ArgumentException>(() => profile.SaveConnection(Server, " "));
        Assert.Equal(Token, profile.TokenFor(Server));
    }

    [Fact]
    public void CorruptedCredentialIsRejectedAndCanBeForgotten()
    {
        var profile = new PrivateProfile(_path);
        profile.SaveConnection(Server, Token);
        using (var key = Registry.CurrentUser.OpenSubKey(_path, writable: true))
        {
            var blob = Assert.IsType<byte[]>(key!.GetValue("ConnectionV2"));
            blob[blob.Length / 2] ^= 1;
            key.SetValue("ConnectionV2", blob);
        }
        Assert.Throws<CryptographicException>(() => profile.TokenFor(Server));
        profile.Forget();
        Assert.Null(profile.SavedServer);
    }

    public void Dispose() => Registry.CurrentUser.DeleteSubKey(_path, throwOnMissingSubKey: false);
}
