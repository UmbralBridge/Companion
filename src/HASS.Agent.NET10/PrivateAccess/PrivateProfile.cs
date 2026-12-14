using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace HASS.Agent.Companion.PrivateAccess;

/// <summary>Per-user storage independent of machine-wide agent and service settings.</summary>
internal sealed class PrivateProfile
{
    internal const string Path = @"Software\HASS.Agent.NET10\Private";
    private const string Connection = "ConnectionV2";
    private readonly string _path;

    internal PrivateProfile(string path = Path) => _path = path;

    internal sealed record Preferences(int Minutes = 5, bool Music = true);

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
            key?.GetValue("CountMusic") is not 0);
    }

    internal void SavePreferences(int minutes, bool music)
    {
        using var key = Registry.CurrentUser.CreateSubKey(_path);
        key.SetValue("IdleMinutes", Math.Clamp(minutes, 1, 240));
        key.SetValue("CountMusic", music ? 1 : 0);
    }

    private static readonly byte[] RulesEntropy = "HASS.Agent.NET10/private/rules/v1"u8.ToArray();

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
                rule is null || !Enum.IsDefined(rule.Kind) || rule.Text is null || rule.Text.Length > 128))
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
        Encoding.UTF8.GetBytes($"HASS.Agent.NET10/private/device/v2|{Environment.MachineName}|{endpoint.AbsoluteUri}");

    private SavedConnection? Read()
    {
        using var key = Registry.CurrentUser.OpenSubKey(_path);
        if (key?.GetValue(Connection) is not byte[] blob) return null;
        var data = ProtectedData.Unprotect(blob, "HASS.Agent.NET10/private/profile/v2"u8.ToArray(), DataProtectionScope.CurrentUser);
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
            var blob = ProtectedData.Protect(data, "HASS.Agent.NET10/private/profile/v2"u8.ToArray(),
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
    }
}
