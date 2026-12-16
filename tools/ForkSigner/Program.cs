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
    // ForkRelease also serves the Windows updater. Localize its diagnostics here.
    Console.Error.WriteLine(error.Message switch
    {
        "Invalid release tag." => "La etiqueta de versión no es válida.",
        "ML-DSA-87 is unavailable. Automatic installation is blocked." => "ML-DSA-87 no está disponible. Se bloqueó la instalación automática.",
        "Expected a raw ML-DSA-87 public key." => "Se requiere una clave pública ML-DSA-87 en formato sin procesar.",
        "This build has no trusted fork signing key." => "Esta compilación carece de una clave de firma de confianza.",
        "Invalid fork release signature." => "La firma de la versión no es válida.",
        "The signed release is expired or does not match the requested update." => "La versión firmada caducó o no corresponde a la actualización solicitada.",
        _ => error.Message
    });
    return 1;
}

static int Run(string[] args)
{
    const string pin = "src/HASS.Agent.NET10/Security/ForkPublicKey.txt";
    if (!File.Exists(pin)) throw new InvalidOperationException("Ejecuta el firmador desde la raíz del repositorio.");
    if (args is ["self-test"])
    {
        ForkRelease.RequireSupport();
        if (!ApprovesSigning("S") || !ApprovesSigning("s") ||
            new string?[] { "N", "n", "", " ", null, "sí", "v10.15.0-beta.9" }.Any(ApprovesSigning))
            throw new InvalidOperationException("Falló la prueba de confirmación de firma.");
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
            if (!verifier.VerifyData(data, signature)) throw new CryptographicException("Falló la comprobación de la clave recuperada.");
            signature[0] ^= 1;
            if (verifier.VerifyData(data, signature)) throw new CryptographicException("La prueba aceptó una firma inválida.");
            Console.WriteLine("Se verificaron el cifrado, la recuperación de la clave y la firma ML-DSA-87.");
        }
        finally { Array.Clear(passphrase); }
    }
    else if (args is ["check-key"] or ["check-key-format"])
    {
        var bytes = Convert.FromBase64String(File.ReadAllText(pin));
        if (bytes.Length == 0) throw new InvalidOperationException("Falta la clave pública. Ejecuta init antes de etiquetar una versión.");
        // CI can inspect the raw pin even on runners without a native ML-DSA provider.
        ForkRelease.ValidatePublicKeySize(bytes);
        if (args[0] == "check-key")
        {
            using var verifier = ForkRelease.ImportVerifier(bytes);
        }
        Console.WriteLine("Huella de la clave pública (SHA-384) " + Convert.ToHexString(SHA384.HashData(bytes)));
    }
    else if (args is ["check-backup", var backup])
    {
        var expected = File.ReadAllText(pin).Trim();
        if (expected.Length == 0) throw new InvalidOperationException("Falta la clave pública.");
        var encrypted = File.ReadAllBytes(OutsideRepository(backup));
        var password = Password("Contraseña de la copia de seguridad");
        try { CheckBackup(encrypted, password, expected); }
        finally { Array.Clear(password); }
        Console.WriteLine("La copia de seguridad coincide con la clave pública configurada.");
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
            throw new CryptographicException("Los archivos de la versión difieren del manifiesto firmado.");
        Console.WriteLine("Manifiesto y ambos archivos de la versión verificados.");
    }
    else if (args is ["init", var secret])
    {
        if (File.ReadAllText(pin).Trim().Length != 0) throw new InvalidOperationException("Ya hay una clave pública configurada.");
        ForkRelease.RequireSupport();
        using var key = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa87);
        var password = Password("Nueva contraseña");
        try
        {
            var repeat = Password("Repite la contraseña");
            try
            {
                if (password.Length < 16 || !password.SequenceEqual(repeat))
                    throw new InvalidOperationException("Las contraseñas deben coincidir y tener al menos 16 caracteres.");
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
            Console.WriteLine("Guarda una copia de la clave cifrada sin conexión. Incluye solo la clave pública en el repositorio.");
        }
        finally { Array.Clear(password); }
    }
    else if (args is ["sign", var path, var tag, var folder, var cosign])
    {
        var installer = ForkRelease.InstallerName(tag);
        var archive = ForkRelease.ArchiveName(tag);
        using var exe = File.OpenRead(Path.Combine(folder, installer));
        using var zip = File.OpenRead(Path.Combine(folder, archive));
        if (exe.Length is <= 0 or > ForkRelease.MaximumBytes || zip.Length == 0) throw new InvalidDataException("El tamaño del instalador o del ZIP no es válido.");
        foreach (var file in new[] { exe.Name, zip.Name })
        {
            if (!Path.IsPathFullyQualified(cosign)) throw new InvalidOperationException("Indica la ruta completa de Cosign.");
            var start = new ProcessStartInfo(OutsideRepository(cosign)) { UseShellExecute = false };
            foreach (var arg in new[] { "verify-blob", "--bundle", file + ".sigstore.json",
                "--certificate-identity", $"https://github.com/{ForkRelease.Repo}/.github/workflows/hass-agent-net10.yml@refs/tags/{tag}",
                "--certificate-oidc-issuer", "https://token.actions.githubusercontent.com", file })
                start.ArgumentList.Add(arg);
            using var process = Process.Start(start) ?? throw new InvalidOperationException("No se pudo iniciar Cosign.");
            process.WaitForExit();
            if (process.ExitCode != 0) throw new CryptographicException("Falló la verificación de Sigstore.");
        }
        var model = new ForkRelease(ForkRelease.Repo, tag, installer, Digest(exe), exe.Length,
            archive, Digest(zip), DateTimeOffset.UtcNow.AddDays(365));
        Console.WriteLine($"Repositorio  {model.Repository}\nVersión      {tag}");
        Console.WriteLine("Ambas firmas de Sigstore están verificadas. Revisa las huellas SHA-384.");
        Console.WriteLine($"{installer}\n{model.Sha384}\n{archive}\n{model.ArchiveSha384}");
        Console.Write($"¿Firmar {tag}? [S/N] ");
        if (!ApprovesSigning(Console.ReadLine()))
        {
            Console.WriteLine("Firma cancelada.");
            return 2;
        }
        ForkRelease.RequireSupport();
        MLDsa signingKey;
        var password = Password("Contraseña de la clave de firma");
        try { signingKey = ImportSecret(password, File.ReadAllBytes(OutsideRepository(path))); }
        catch (CryptographicException error)
        {
            throw new CryptographicException("No se pudo descifrar la clave de firma. Comprueba la contraseña y el archivo .p8.", error);
        }
        finally { Array.Clear(password); }
        using var key = signingKey;
        if (key.Algorithm != MLDsaAlgorithm.MLDsa87) throw new CryptographicException("Se requiere una clave privada ML-DSA-87.");
        var pinned = File.ReadAllText(pin).Trim();
        if (Public(key) != pinned) throw new InvalidOperationException("La clave de firma no corresponde a la clave pública configurada.");
        var json = JsonSerializer.SerializeToUtf8Bytes(model);
        var signature = key.SignData(json);
        ForkRelease.Verify(json, signature, pinned, ForkRelease.Repo, tag, installer, DateTimeOffset.UtcNow);
        File.WriteAllBytes(Path.Combine(folder, ForkRelease.Manifest), json);
        File.WriteAllBytes(Path.Combine(folder, ForkRelease.Signature), signature);
        Console.WriteLine("Clave pública y manifiesto firmado verificados.");
    }
    else
    {
        Console.Error.WriteLine("Uso del firmador\nself-test | init <ruta-clave-externa> | check-key | check-key-format | check-backup <ruta-clave-externa> | verify <etiqueta> <carpeta> | sign <ruta-clave-externa> <etiqueta> <carpeta> <cosign.exe>");
        return 1;
    }
    return 0;
}

static bool ApprovesSigning(string? answer) => answer?.Trim() is "S" or "s";

static void CheckBackup(byte[] encrypted, char[] password, string expected)
{
    using var verifier = ForkRelease.ImportVerifier(Convert.FromBase64String(expected));
    using var restored = ImportSecret(password, encrypted);
    var challenge = RandomNumberGenerator.GetBytes(64);
    if (restored.Algorithm != MLDsaAlgorithm.MLDsa87 || Public(restored) != expected
        || !verifier.VerifyData(challenge, restored.SignData(challenge)))
        throw new CryptographicException("La copia de seguridad no coincide con la clave de firma configurada.");
}

static string OutsideRepository(string path)
{
    var full = Path.GetFullPath(path);
    if (full.StartsWith(Environment.CurrentDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("Usa una ruta fuera del repositorio para la clave cifrada y Cosign.");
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
    if (Console.IsInputRedirected) throw new InvalidOperationException("Usa una terminal interactiva.");
    Console.Write(prompt + " > ");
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
                if (length == buffer.Length) throw new InvalidOperationException("La contraseña es demasiado larga.");
                buffer[length++] = input.KeyChar;
            }
        }
    }
    finally { Array.Clear(buffer); }
}
