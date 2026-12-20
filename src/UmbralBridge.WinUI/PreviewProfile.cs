using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.UI.Xaml;
using UmbralBridge.Companion.Localization;
using UmbralBridge.Companion.PrivateAccess;

namespace UmbralBridge.WinUI;

internal sealed record PreviewSettings(string Language, bool Startup, int Minutes, bool Music, bool Audio,
    bool Betas, ElementTheme Theme, PrivateRules Rules)
{
    internal static PreviewSettings Default => new(Strings.SystemLanguage, true, 5, true, false, true,
        ElementTheme.Default, PrivateRules.Default);

    internal bool Matches(PreviewSettings other) =>
        (this with { Rules = other.Rules }) == other && Rules.SendWindow == other.Rules.SendWindow &&
        Rules.SendMedia == other.Rules.SendMedia && Rules.Slots.SequenceEqual(other.Rules.Slots);

    internal void Validate()
    {
        if (Minutes is < 1 or > 240 || !Enum.IsDefined(Theme) ||
            (Language != Strings.SystemLanguage && !Strings.AvailableLanguages.Contains(Language)) ||
            Rules?.Slots is not { Length: 4 } || Rules.Slots.Any(r => r is null || !Enum.IsDefined(r.Kind) ||
                r.Name is null || r.Name.Length > 64 || r.Name.Any(char.IsControl) ||
                r.Text is null || r.Text.Length > 128 ||
                (NeedsPattern(r.Kind) && string.IsNullOrWhiteSpace(r.Text))))
            throw new InvalidDataException();
    }

    internal static bool NeedsPattern(RuleKind kind) => kind is not (RuleKind.Off or RuleKind.Playing);
}

// Separate from the installed client's registry, pairing credentials and startup registration.
internal sealed class PreviewProfile(string directory)
{
    private static readonly byte[] Entropy = "UmbralBridge/WinUI/preview/v1"u8.ToArray();
    private readonly string file = Path.Combine(directory, "preferences.v1.dat");

    internal bool Exists => File.Exists(file);

    internal PreviewSettings Load()
    {
        byte[] blob;
        try { blob = File.ReadAllBytes(file); }
        catch (FileNotFoundException) { return PreviewSettings.Default; }
        catch (DirectoryNotFoundException) { return PreviewSettings.Default; }
        byte[] clear = ProtectedData.Unprotect(blob, Entropy, DataProtectionScope.CurrentUser);
        try
        {
            var settings = JsonSerializer.Deserialize<PreviewSettings>(clear) ?? throw new InvalidDataException();
            settings.Validate();
            return settings;
        }
        finally { CryptographicOperations.ZeroMemory(clear); }
    }

    internal void Save(PreviewSettings settings)
    {
        settings.Validate();
        Directory.CreateDirectory(directory);
        string temp = Path.Combine(directory, Path.GetRandomFileName());
        byte[] clear = JsonSerializer.SerializeToUtf8Bytes(settings);
        try
        {
            File.WriteAllBytes(temp, ProtectedData.Protect(clear, Entropy, DataProtectionScope.CurrentUser));
            File.Move(temp, file, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clear);
            File.Delete(temp);
        }
    }
}
