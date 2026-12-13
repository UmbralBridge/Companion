using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HASS.Agent.Companion.Security;

/// <summary>The offline signer and the installed client share the same release format.</summary>
internal sealed record ForkRelease(string Repository, string Tag, string Installer, string Sha384,
    long Bytes, string Archive, string ArchiveSha384, DateTimeOffset Expires)
{
    internal const string Repo = "genio720/HASS.Agent.NET10";
    internal const string Manifest = "release-manifest.json";
    internal const string Signature = "release-manifest.sig";
    internal const long MaximumBytes = 512L * 1024 * 1024;

    internal static string VersionOf(string tag)
    {
        if (tag.Length > 64 || !Regex.IsMatch(tag, @"\Av[0-9]+\.[0-9]+\.[0-9]+(?:-(?:alpha|beta|rc)\.[0-9]+)?\z",
            RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
            throw new InvalidDataException("Invalid release tag.");
        return tag[1..];
    }

    internal static string InstallerName(string tag) => $"HASS.Agent.NET10-Setup-{VersionOf(tag)}.exe";
    internal static string ArchiveName(string tag) => $"HASS.Agent.NET10-win-x64-{VersionOf(tag)}.zip";

    internal static void RequireSupport()
    {
        if (!MLDsa.IsSupported)
            throw new PlatformNotSupportedException("ML-DSA-87 is unavailable. Automatic installation is blocked.");
    }

    internal static MLDsa ImportVerifier(byte[] encoded)
    {
        RequireSupport();
        ValidatePublicKeySize(encoded);
        return MLDsa.ImportMLDsaPublicKey(MLDsaAlgorithm.MLDsa87, encoded);
    }

    internal static void ValidatePublicKeySize(byte[] encoded)
    {
        if (encoded.Length != MLDsaAlgorithm.MLDsa87.PublicKeySizeInBytes)
            throw new CryptographicException("Expected a raw ML-DSA-87 public key.");
    }

    internal static ForkRelease Verify(byte[] manifest, byte[] signature, string publicKey,
        string repository, string tag, string installer, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(publicKey))
            throw new InvalidOperationException("This build has no trusted fork signing key.");
        using var key = ImportVerifier(Convert.FromBase64String(publicKey));
        if (signature.Length != MLDsaAlgorithm.MLDsa87.SignatureSizeInBytes || !key.VerifyData(manifest, signature))
            throw new CryptographicException("Invalid fork release signature.");

        var release = JsonSerializer.Deserialize<ForkRelease>(manifest);
        if (release is null || repository != Repo || release.Repository != repository || release.Tag != tag
            || installer != InstallerName(tag) || release.Installer != installer || release.Archive != ArchiveName(tag)
            || release.Bytes is <= 0 or > MaximumBytes || release.Expires <= now
            || release.Sha384?.Length != 96 || release.ArchiveSha384?.Length != 96)
            throw new InvalidDataException("The signed release is expired or does not match the requested update.");
        return release;
    }

    internal async Task CopyVerifiedAsync(Stream source, Stream output, CancellationToken token)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA384);
        var buffer = new byte[81920];
        long length = 0;
        int count;
        while ((count = await source.ReadAsync(buffer, token)) != 0)
        {
            length += count;
            if (length > Bytes) throw new InvalidDataException("Installer exceeds signed length.");
            hash.AppendData(buffer, 0, count);
            await output.WriteAsync(buffer.AsMemory(0, count), token);
        }
        if (length != Bytes || Convert.ToHexString(hash.GetHashAndReset()) != Sha384)
            throw new CryptographicException("Installer does not match the signed SHA-384 digest.");
    }
}
