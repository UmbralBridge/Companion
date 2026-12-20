using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace UmbralBridge.Companion.PrivateAccess;

/// <summary>Per-user storage independent of machine-wide agent and service settings.</summary>
internal sealed class PrivateProfile
{
    internal const string Path = @"Software\UmbralBridge\Private";
    private const string Connection = "ConnectionV2";
    private readonly string _path;

    internal PrivateProfile(string path = Path) => _path = path;

    internal sealed record Preferences(int Minutes = 5, bool Music = true, bool AudioFallback = false);

    internal sealed record Settings(string Server, string Language, bool Startup, bool Remember,
        int Minutes, bool Music, bool Betas, bool AudioFallback = false);

    internal bool Remember
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(_path);
            return key?.GetValue("Remember") is int value ? value == 1 : HasCredential;
        }
    }

    internal void SaveSettings(Settings settings, bool previousStartup, Action<bool> setStartup)
    {
        var address = settings.Server.Trim();
        var current = Read();
        if (current is not null || address is not ("" or "https://"))
        {
            var endpoint = PrivateClient.Endpoint(address);
            if (current?.ProtectedToken is not null && PrivateClient.Endpoint(current.Server) != endpoint)
                throw new InvalidOperationException("Forget the paired server before replacing it.");
        }
        else address = "";

        using var key = Registry.CurrentUser.CreateSubKey(_path);
        string[] names = [Connection, "ConnectionV1", "Language", "IdleMinutes", "CountMusic", "AudioFallback", "IncludeBetas", "Remember"];
        var previous = names.ToDictionary(name => name, name => key.GetValue(name));
        var changeStartup = previousStartup != settings.Startup;
        if (changeStartup) setStartup(settings.Startup);
        try
        {
            if (address.Length > 0)
                Write(new SavedConnection { Server = address, ProtectedToken = settings.Remember ? current?.ProtectedToken : null });
            key.SetValue("Language", settings.Language);
            key.SetValue("Remember", settings.Remember ? 1 : 0);
            SavePreferences(settings.Minutes, settings.Music, settings.AudioFallback);
            IncludeBetas = settings.Betas;
        }
        catch
        {
            try
            {
                foreach (var (name, value) in previous)
                {
                    if (value is null) key.DeleteValue(name, false);
                    else key.SetValue(name, value);
                }
            }
            finally { if (changeStartup) setStartup(previousStartup); }
            throw;
        }
    }

    internal bool IncludeBetas
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(_path);
            return key?.GetValue("IncludeBetas") is 1;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(_path);
            key.SetValue("IncludeBetas", value ? 1 : 0);
        }
    }

    internal Preferences ReadPreferences()
    {
        using var key = Registry.CurrentUser.OpenSubKey(_path);
        return new Preferences(key?.GetValue("IdleMinutes") is int minutes and >= 1 and <= 240 ? minutes : 5,
            key?.GetValue("CountMusic") is not 0, key?.GetValue("AudioFallback") is 1);
    }

    internal void SavePreferences(int minutes, bool music, bool audioFallback = false)
    {
        using var key = Registry.CurrentUser.CreateSubKey(_path);
        key.SetValue("IdleMinutes", Math.Clamp(minutes, 1, 240));
        key.SetValue("CountMusic", music ? 1 : 0);
        key.SetValue("AudioFallback", audioFallback ? 1 : 0);
    }

    private static readonly byte[] RulesEntropy = "UmbralBridge/private/rules/v1"u8.ToArray();

    internal PrivateRules ReadRules()
    {
        using var key = Registry.CurrentUser.OpenSubKey(_path);
        var value = key?.GetValue("RulesV1");
        if (value is null) return PrivateRules.Default;
        if (value is not byte[] blob) throw new InvalidDataException();
        var clear = ProtectedData.Unprotect(blob, RulesEntropy, DataProtectionScope.CurrentUser);
        try
        {
            var settings = JsonSerializer.Deserialize<PrivateRules>(clear);
            if (settings?.Slots is not { Length: 4 } || settings.Slots.Any(rule =>
                rule is null || !Enum.IsDefined(rule.Kind) || rule.Text is null || rule.Text.Length > 128 ||
                rule.Name is null || rule.Name.Length > 64 || rule.Name.Any(char.IsControl)))
                throw new InvalidDataException();
            return settings;
        }
        finally { CryptographicOperations.ZeroMemory(clear); }
    }

    internal void SaveRules(PrivateRules rules)
    {
        var clear = JsonSerializer.SerializeToUtf8Bytes(rules);
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(_path);
            key.SetValue("RulesV1", ProtectedData.Protect(clear, RulesEntropy, DataProtectionScope.CurrentUser));
        }
        finally { CryptographicOperations.ZeroMemory(clear); }
    }

    private sealed class SavedConnection
    {
        public required string Server { get; init; }
        public byte[]? ProtectedToken { get; init; }
    }

    private static byte[] Entropy(Uri endpoint) =>
        Encoding.UTF8.GetBytes($"UmbralBridge/private/device/v2|{Environment.MachineName}|{endpoint.AbsoluteUri}");

    private SavedConnection? Read()
    {
        using var key = Registry.CurrentUser.OpenSubKey(_path);
        if (key?.GetValue(Connection) is not byte[] blob) return null;
        var data = ProtectedData.Unprotect(blob, "UmbralBridge/private/profile/v2"u8.ToArray(), DataProtectionScope.CurrentUser);
        try
        {
            var saved = JsonSerializer.Deserialize<SavedConnection>(data) ?? throw new InvalidDataException();
            _ = PrivateClient.Endpoint(saved.Server);
            return saved;
        }
        finally { CryptographicOperations.ZeroMemory(data); }
    }

    internal string? SavedServer => Read()?.Server;

    internal bool HasCredential => Read()?.ProtectedToken is not null;

    internal void SaveServer(string server)
    {
        var endpoint = PrivateClient.Endpoint(server);
        var current = Read();
        if (current?.ProtectedToken is not null && PrivateClient.Endpoint(current.Server) != endpoint)
            throw new InvalidOperationException("Forget the paired server before replacing it.");
        Write(new SavedConnection { Server = server, ProtectedToken = current?.ProtectedToken });
    }

    internal void ForgetCredential()
    {
        if (SavedServer is string server) Write(new SavedConnection { Server = server });
    }

    private void Write(SavedConnection saved)
    {
        var data = JsonSerializer.SerializeToUtf8Bytes(saved);
        try
        {
            var blob = ProtectedData.Protect(data, "UmbralBridge/private/profile/v2"u8.ToArray(),
                DataProtectionScope.CurrentUser);
            using var key = Registry.CurrentUser.CreateSubKey(_path);
            key.SetValue(Connection, blob, RegistryValueKind.Binary);
            key.DeleteValue("ConnectionV1", throwOnMissingValue: false);
        }
        finally { CryptographicOperations.ZeroMemory(data); }
    }

    internal void SaveConnection(string server, string token)
    {
        var endpoint = PrivateClient.Endpoint(server);
        if (!PrivateClient.IsHex(token, 64)) throw new ArgumentException(nameof(token));
#if WINUI_CLIENT
        // A newly remembered pairing supersedes an old "do not remember" choice.
        if (!HasCredential && !Remember)
        {
            using var key = Registry.CurrentUser.OpenSubKey(_path, writable: true);
            key?.DeleteValue("Remember", throwOnMissingValue: false);
        }
#endif
        var clear = Encoding.UTF8.GetBytes(token);
        try
        {
            Write(new SavedConnection
            {
                Server = server,
                ProtectedToken = ProtectedData.Protect(clear, Entropy(endpoint), DataProtectionScope.CurrentUser)
            });
        }
        finally { CryptographicOperations.ZeroMemory(clear); }
    }

    internal string? TokenFor(string server)
    {
        var endpoint = PrivateClient.Endpoint(server);
        var saved = Read();
        if (saved?.ProtectedToken is null || PrivateClient.Endpoint(saved.Server) != endpoint) return null;
        var clear = ProtectedData.Unprotect(saved.ProtectedToken, Entropy(endpoint), DataProtectionScope.CurrentUser);
        try { return Encoding.UTF8.GetString(clear); }
        finally { CryptographicOperations.ZeroMemory(clear); }
    }

    internal void Forget()
    {
        using var key = Registry.CurrentUser.OpenSubKey(_path, writable: true);
        key?.DeleteValue("ConnectionV1", throwOnMissingValue: false);
        key?.DeleteValue(Connection, throwOnMissingValue: false);
        key?.DeleteValue("Remember", throwOnMissingValue: false);
    }
}
