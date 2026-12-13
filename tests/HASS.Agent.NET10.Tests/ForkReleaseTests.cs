using System.Security.Cryptography;
using System.Text.Json;
using HASS.Agent.Companion.Security;

namespace HASS.Agent.Companion.Tests;

public class ForkReleaseTests
{
    private const string Tag = "v10.15.0-beta.1";
    private static readonly byte[] Content = "installer"u8.ToArray();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly ForkRelease Model = new(ForkRelease.Repo, Tag, ForkRelease.InstallerName(Tag),
        Convert.ToHexString(SHA256.HashData(Content)), Content.Length, ForkRelease.ArchiveName(Tag),
        new string('A', 64), Now.AddDays(1));

    [Fact]
    public void OnlyThePinnedKeyCanAuthorizeAnExactRelease()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pin = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
        var data = JsonSerializer.SerializeToUtf8Bytes(Model);
        var sig = key.SignData(data, HashAlgorithmName.SHA256);
        ForkRelease Verify(string trusted, string tag = Tag, string repo = ForkRelease.Repo, int day = 0) =>
            ForkRelease.Verify(data, sig, trusted, repo, tag, Model.Installer, Now.AddDays(day));

        Assert.Equal(Model, Verify(pin));
        Assert.Throws<InvalidOperationException>(() => Verify(""));
        Assert.Throws<CryptographicException>(() => Verify(Convert.ToBase64String(other.ExportSubjectPublicKeyInfo())));
        Assert.Throws<InvalidDataException>(() => Verify(pin, "v10.15.1"));
        Assert.Throws<InvalidDataException>(() => Verify(pin, repo: "other/repo"));
        Assert.Throws<InvalidDataException>(() => Verify(pin, day: 1));
        data[1] ^= 1;
        Assert.Throws<CryptographicException>(() => Verify(pin));
        data[1] ^= 1;
        sig[1] ^= 1;
        Assert.Throws<CryptographicException>(() => Verify(pin));
    }

    [Fact]
    public async Task RejectsModifiedTruncatedAndOversizedDownloads()
    {
        var token = TestContext.Current.CancellationToken;
        using var copy = new MemoryStream();
        await Model.CopyVerifiedAsync(new MemoryStream(Content), copy, token);
        Assert.Equal(Content, copy.ToArray());
        await Assert.ThrowsAsync<CryptographicException>(() =>
            Model.CopyVerifiedAsync(new MemoryStream("Installer"u8.ToArray()), Stream.Null, token));
        await Assert.ThrowsAsync<CryptographicException>(() =>
            Model.CopyVerifiedAsync(new MemoryStream(Content[..^1]), Stream.Null, token));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            Model.CopyVerifiedAsync(new MemoryStream([.. Content, 0]), Stream.Null, token));
    }
}
