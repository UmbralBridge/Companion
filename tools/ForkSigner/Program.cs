using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using HASS.Agent.Companion.Security;

try
{
    return Run(args);
}
catch (Exception error)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}

static int Run(string[] args)
{
    const string pin = "src/HASS.Agent.NET10/Security/ForkPublicKey.txt";
    if (!File.Exists(pin)) throw new InvalidOperationException("Run from the repository root.");
    if (args is ["check-key"])
    {
        using var verifier = ECDsa.Create();
        var bytes = Convert.FromBase64String(File.ReadAllText(pin));
        if (bytes.Length == 0) throw new InvalidOperationException("No public key configured. Run init before tagging a release.");
        verifier.ImportSubjectPublicKeyInfo(bytes, out var read);
        if (read != bytes.Length || verifier.ExportParameters(false).Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value)
            throw new CryptographicException("Expected a P-256 public key.");
        Console.WriteLine("Public key fingerprint (SHA-256) " + Convert.ToHexString(SHA256.HashData(bytes)));
    }
    else if (args is ["verify", var version, var directory])
    {
        var name = ForkRelease.InstallerName(version);
        var verified = ForkRelease.Verify(File.ReadAllBytes(Path.Combine(directory, ForkRelease.Manifest)),
            File.ReadAllBytes(Path.Combine(directory, ForkRelease.Signature)), File.ReadAllText(pin).Trim(),
            ForkRelease.Repo, version, name, DateTimeOffset.UtcNow);
        using var binary = File.OpenRead(Path.Combine(directory, name));
        using var package = File.OpenRead(Path.Combine(directory, verified.Archive));
        if (binary.Length != verified.Bytes || Digest(binary) != verified.Sha256 || Digest(package) != verified.ArchiveSha256)
            throw new CryptographicException("Release contents differ from the signed manifest.");
        Console.WriteLine("Verified the manifest and both release files.");
    }
    else if (args is ["init", var secret])
    {
        if (File.ReadAllText(pin).Trim().Length != 0) throw new InvalidOperationException("Public key already configured.");
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var password = Password("New passphrase");
        try
        {
            var repeat = Password("Repeat passphrase");
            try
            {
                if (password.Length < 16 || !password.SequenceEqual(repeat))
                    throw new InvalidOperationException("Use matching passphrases of at least 16 characters.");
            }
            finally { Array.Clear(repeat); }
            var encrypted = key.ExportEncryptedPkcs8PrivateKey(password,
                new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 600000));
            using (var output = File.Open(OutsideRepository(secret), FileMode.CreateNew, FileAccess.Write, FileShare.None))
                output.Write(encrypted);
            File.WriteAllText(pin, Public(key) + Environment.NewLine);
            Console.WriteLine("Back up the encrypted key offline. Commit only the public key.");
        }
        finally { Array.Clear(password); }
    }
    else if (args is ["sign", var path, var tag, var folder, var cosign])
    {
        var installer = ForkRelease.InstallerName(tag);
        var archive = ForkRelease.ArchiveName(tag);
        using var exe = File.OpenRead(Path.Combine(folder, installer));
        using var zip = File.OpenRead(Path.Combine(folder, archive));
        if (exe.Length is <= 0 or > ForkRelease.MaximumBytes || zip.Length == 0) throw new InvalidDataException();
        foreach (var file in new[] { exe.Name, zip.Name })
        {
            if (!Path.IsPathFullyQualified(cosign)) throw new InvalidOperationException("Supply the full path to Cosign.");
            var start = new ProcessStartInfo(OutsideRepository(cosign)) { UseShellExecute = false };
            foreach (var arg in new[] { "verify-blob", "--bundle", file + ".sigstore.json",
                "--certificate-identity", $"https://github.com/{ForkRelease.Repo}/.github/workflows/hass-agent-net10.yml@refs/tags/{tag}",
                "--certificate-oidc-issuer", "https://token.actions.githubusercontent.com", file })
                start.ArgumentList.Add(arg);
            using var process = Process.Start(start) ?? throw new InvalidOperationException("Cosign unavailable.");
            process.WaitForExit();
            if (process.ExitCode != 0) throw new CryptographicException("Sigstore verification failed.");
        }
        var model = new ForkRelease(ForkRelease.Repo, tag, installer, Digest(exe), exe.Length,
            archive, Digest(zip), DateTimeOffset.UtcNow.AddDays(365));
        Console.WriteLine($"{model.Repository} {tag}\n{installer} {model.Sha256}\n{archive} {model.ArchiveSha256}");
        Console.WriteLine("After verifying both Sigstore bundles and reviewing the tag, type the tag to approve signing.");
        if (Console.ReadLine() != tag) return 1;
        using var key = ECDsa.Create();
        var password = Password("Signing passphrase");
        try { key.ImportEncryptedPkcs8PrivateKey(password, File.ReadAllBytes(OutsideRepository(path)), out _); }
        finally { Array.Clear(password); }
        var pinned = File.ReadAllText(pin).Trim();
        if (Public(key) != pinned) throw new InvalidOperationException("Wrong signing key.");
        var json = JsonSerializer.SerializeToUtf8Bytes(model);
        var signature = key.SignData(json, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        ForkRelease.Verify(json, signature, pinned, ForkRelease.Repo, tag, installer, DateTimeOffset.UtcNow);
        File.WriteAllBytes(Path.Combine(folder, ForkRelease.Manifest), json);
        File.WriteAllBytes(Path.Combine(folder, ForkRelease.Signature), signature);
        Console.WriteLine("Verified both the public key and the signed manifest.");
    }
    else
    {
        Console.Error.WriteLine("Usage: init <external-key-path> | check-key | verify <tag> <folder> | sign <external-key-path> <tag> <folder> <cosign.exe>");
        return 1;
    }
    return 0;
}

static string OutsideRepository(string path)
{
    var full = Path.GetFullPath(path);
    if (full.StartsWith(Environment.CurrentDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("Keep the encrypted signing key outside the checkout.");
    return full;
}

static string Digest(Stream input) => Convert.ToHexString(SHA256.HashData(input));
static string Public(ECDsa key) => Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());

static char[] Password(string prompt)
{
    if (Console.IsInputRedirected) throw new InvalidOperationException("Use an interactive terminal.");
    Console.Write(prompt + ": ");
    var buffer = new char[256];
    var length = 0;
    try
    {
        while (true)
        {
            var input = Console.ReadKey(intercept: true);
            if (input.Key == ConsoleKey.Enter) { Console.WriteLine(); return buffer[..length]; }
            if (input.Key == ConsoleKey.Backspace && length > 0) buffer[--length] = '\0';
            else if (!char.IsControl(input.KeyChar))
            {
                if (length == buffer.Length) throw new InvalidOperationException("Passphrase too long.");
                buffer[length++] = input.KeyChar;
            }
        }
    }
    finally { Array.Clear(buffer); }
}
