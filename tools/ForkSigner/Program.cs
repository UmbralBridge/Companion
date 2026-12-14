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
    if (args is ["self-test"])
    {
        ForkRelease.RequireSupport();
        using var ephemeral = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa87);
        var passphrase = new char[48];
        RandomNumberGenerator.Fill(System.Runtime.InteropServices.MemoryMarshal.AsBytes(passphrase.AsSpan()));
        for (var i = 0; i < passphrase.Length; ++i) passphrase[i] = (char)('!' + passphrase[i] % 90);
        try
        {
            var backup = ExportSecret(ephemeral, passphrase);
            CheckBackup(backup, passphrase, Public(ephemeral));
            using var restored = ImportSecret(passphrase, backup);
            using var verifier = ForkRelease.ImportVerifier(ephemeral.ExportMLDsaPublicKey());
            var data = "ML-DSA-87 release signer self-test"u8.ToArray();
            var signature = restored.SignData(data);
            if (!verifier.VerifyData(data, signature)) throw new CryptographicException("Round trip failed.");
            signature[0] ^= 1;
            if (verifier.VerifyData(data, signature)) throw new CryptographicException("Invalid signature accepted.");
            Console.WriteLine("ML-DSA-87 encrypted key round trip and verification passed.");
        }
        finally { Array.Clear(passphrase); }
    }
    else if (args is ["check-key"] or ["check-key-format"])
    {
        var bytes = Convert.FromBase64String(File.ReadAllText(pin));
        if (bytes.Length == 0) throw new InvalidOperationException("No public key configured. Run init before tagging a release.");
        // CI can inspect the raw pin even on runners without a native ML-DSA provider.
        ForkRelease.ValidatePublicKeySize(bytes);
        if (args[0] == "check-key")
        {
            using var verifier = ForkRelease.ImportVerifier(bytes);
        }
        Console.WriteLine("Public key fingerprint (SHA-384) " + Convert.ToHexString(SHA384.HashData(bytes)));
    }
    else if (args is ["check-backup", var backup])
    {
        var expected = File.ReadAllText(pin).Trim();
        if (expected.Length == 0) throw new InvalidOperationException("No public key configured.");
        var encrypted = File.ReadAllBytes(OutsideRepository(backup));
        var password = Password("Backup passphrase");
        try { CheckBackup(encrypted, password, expected); }
        finally { Array.Clear(password); }
        Console.WriteLine("Backup verified against the configured public key.");
    }
    else if (args is ["verify", var version, var directory])
    {
        var name = ForkRelease.InstallerName(version);
        var verified = ForkRelease.Verify(File.ReadAllBytes(Path.Combine(directory, ForkRelease.Manifest)),
            File.ReadAllBytes(Path.Combine(directory, ForkRelease.Signature)), File.ReadAllText(pin).Trim(),
            ForkRelease.Repo, version, name, DateTimeOffset.UtcNow);
        using var binary = File.OpenRead(Path.Combine(directory, name));
        using var package = File.OpenRead(Path.Combine(directory, verified.Archive));
        if (binary.Length != verified.Bytes || Digest(binary) != verified.Sha384 || Digest(package) != verified.ArchiveSha384)
            throw new CryptographicException("Release contents differ from the signed manifest.");
        Console.WriteLine("Verified the manifest and both release files.");
    }
    else if (args is ["init", var secret])
    {
        if (File.ReadAllText(pin).Trim().Length != 0) throw new InvalidOperationException("Public key already configured.");
        ForkRelease.RequireSupport();
        using var key = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa87);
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
            var encrypted = ExportSecret(key, password);
            using (var output = File.Open(OutsideRepository(secret), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                output.Write(encrypted);
                output.Flush(flushToDisk: true);
                output.Position = 0;
                output.ReadExactly(encrypted);
                CheckBackup(encrypted, password, Public(key));
            }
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
        Console.WriteLine($"{model.Repository} {tag}\n{installer} {model.Sha384}\n{archive} {model.ArchiveSha384}");
        Console.WriteLine("After verifying both Sigstore bundles and reviewing the tag, type the tag to approve signing.");
        if (Console.ReadLine() != tag) return 1;
        ForkRelease.RequireSupport();
        MLDsa signingKey;
        var password = Password("Signing passphrase");
        try { signingKey = ImportSecret(password, File.ReadAllBytes(OutsideRepository(path))); }
        finally { Array.Clear(password); }
        using var key = signingKey;
        if (key.Algorithm != MLDsaAlgorithm.MLDsa87) throw new CryptographicException("Expected an ML-DSA-87 private key.");
        var pinned = File.ReadAllText(pin).Trim();
        if (Public(key) != pinned) throw new InvalidOperationException("Wrong signing key.");
        var json = JsonSerializer.SerializeToUtf8Bytes(model);
        var signature = key.SignData(json);
        ForkRelease.Verify(json, signature, pinned, ForkRelease.Repo, tag, installer, DateTimeOffset.UtcNow);
        File.WriteAllBytes(Path.Combine(folder, ForkRelease.Manifest), json);
        File.WriteAllBytes(Path.Combine(folder, ForkRelease.Signature), signature);
        Console.WriteLine("Verified both the public key and the signed manifest.");
    }
    else
    {
        Console.Error.WriteLine("Usage: self-test | init <external-key-path> | check-key | check-backup <external-key-path> | verify <tag> <folder> | sign <external-key-path> <tag> <folder> <cosign.exe>");
        return 1;
    }
    return 0;
}

static void CheckBackup(byte[] encrypted, char[] password, string expected)
{
    using var verifier = ForkRelease.ImportVerifier(Convert.FromBase64String(expected));
    using var restored = ImportSecret(password, encrypted);
    var challenge = RandomNumberGenerator.GetBytes(64);
    if (restored.Algorithm != MLDsaAlgorithm.MLDsa87 || Public(restored) != expected
        || !verifier.VerifyData(challenge, restored.SignData(challenge)))
        throw new CryptographicException("Backup does not match the configured signing key.");
}

static string OutsideRepository(string path)
{
    var full = Path.GetFullPath(path);
    if (full.StartsWith(Environment.CurrentDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("Keep the encrypted signing key outside the checkout.");
    return full;
}

static string Digest(Stream input) => Convert.ToHexString(SHA384.HashData(input));
static string Public(MLDsa key) => Convert.ToBase64String(key.ExportMLDsaPublicKey());

// .NET 10 marks only the ML-DSA PKCS#8 serialization APIs used here as experimental.
#pragma warning disable SYSLIB5006
static byte[] ExportSecret(MLDsa key, char[] password) =>
    key.ExportEncryptedPkcs8PrivateKey(password.AsSpan(),
        new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 600000));

static MLDsa ImportSecret(char[] password, byte[] encrypted) =>
    MLDsa.ImportEncryptedPkcs8PrivateKey(password.AsSpan(), encrypted);
#pragma warning restore SYSLIB5006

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
