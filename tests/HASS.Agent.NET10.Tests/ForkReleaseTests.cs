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
        Convert.ToHexString(SHA384.HashData(Content)), Content.Length, ForkRelease.ArchiveName(Tag),
        new string('A', 96), Now.AddDays(1));

    [Fact]
    public void OnlyThePinnedKeyCanAuthorizeAnExactRelease()
    {
        Assert.SkipUnless(MLDsa.IsSupported, "Native ML-DSA unavailable.");
        using var key = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa87);
        using var other = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa87);
        var pin = Convert.ToBase64String(key.ExportMLDsaPublicKey());
        var data = JsonSerializer.SerializeToUtf8Bytes(Model);
        var sig = key.SignData(data);
        ForkRelease Verify(string trusted, string tag = Tag, string repo = ForkRelease.Repo, int day = 0) =>
            ForkRelease.Verify(data, sig, trusted, repo, tag, Model.Installer, Now.AddDays(day));

        Assert.Equal(Model, Verify(pin));
        Assert.Throws<InvalidOperationException>(() => Verify(""));
        Assert.Throws<CryptographicException>(() => Verify(Convert.ToBase64String(other.ExportMLDsaPublicKey())));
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
    public void RejectsOtherParameterSetsAndTruncatedSignatures()
    {
        Assert.SkipUnless(MLDsa.IsSupported, "Native ML-DSA unavailable.");
        foreach (var algorithm in new[] { MLDsaAlgorithm.MLDsa44, MLDsaAlgorithm.MLDsa65 })
        {
            using var other = MLDsa.GenerateKey(algorithm);
            Assert.Throws<CryptographicException>(() => ForkRelease.ImportVerifier(other.ExportMLDsaPublicKey()));
        }
        using var key = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa87);
        var bytes = key.ExportMLDsaPublicKey();
        Assert.Throws<CryptographicException>(() => ForkRelease.ImportVerifier([.. bytes, 0]));
        var data = JsonSerializer.SerializeToUtf8Bytes(Model);
        var signature = key.SignData(data);
        Assert.Throws<CryptographicException>(() => ForkRelease.Verify(data, signature[..^1],
            Convert.ToBase64String(bytes), ForkRelease.Repo, Tag, Model.Installer, Now));
    }

    [Theory]
    [InlineData(256)]
    [InlineData(384)]
    public void RejectsClassicalSignaturesEvenWithTheMatchingKey(int bits)
    {
        using var key = ECDsa.Create(bits == 256 ? ECCurve.NamedCurves.nistP256 : ECCurve.NamedCurves.nistP384);
        var pin = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
        var data = JsonSerializer.SerializeToUtf8Bytes(Model);
        var signature = key.SignData(data, HashAlgorithmName.SHA384);
        Assert.True(key.VerifyData(data, signature, HashAlgorithmName.SHA384));
        void Verify() => ForkRelease.Verify(data, signature, pin, ForkRelease.Repo, Tag, Model.Installer, Now);
        if (MLDsa.IsSupported) Assert.Throws<CryptographicException>(Verify);
        else Assert.Throws<PlatformNotSupportedException>(Verify);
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
