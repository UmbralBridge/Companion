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
        profile.SavePreferences(30, false);
        profile.SaveConnection(Server, Token);
        profile.Forget();
        profile.Forget();
        Assert.Null(profile.SavedServer);
        Assert.Null(profile.TokenFor(Server));
        Assert.Equal(new PrivateProfile.Preferences(30, false), new PrivateProfile(_path).ReadPreferences());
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
