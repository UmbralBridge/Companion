using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text.Json;
using Microsoft.Win32;
using UmbralBridge.Companion.PrivateAccess;

namespace UmbralBridge.Companion.PowerService;

internal static class PowerSetup
{
    internal const string Name = "UmbralBridge.Power";
    private const string KeyPath = @"SOFTWARE\" + Name;
    private const string ValueName = "Connection";

    internal static string ServicePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        "UmbralBridge", "UmbralBridge.exe");
    internal static string PairingPath => Path.Combine(Path.GetDirectoryName(ServicePath)!, "WinUI", "UmbralBridge.WinUI.exe");

    internal static bool TrustedInstallation() =>
        new[] { ServicePath, PairingPath, Path.GetDirectoryName(ServicePath)!, Path.GetDirectoryName(PairingPath)! }
            .All(path => !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint));

    internal static int Run(string command)
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
#if !WINUI_CLIENT
            if (command == "--power-service")
            {
                if (Environment.UserInteractive || identity.User?.IsWellKnown(WellKnownSidType.LocalServiceSid) != true)
                    return 1;
                using var service = new MachinePowerService();
                ServiceBase.Run(service);
                return 0;
            }

#endif
            if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) return 1;
            using var existing = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + Name);
            if (command is "--remove-power" or "--stop-power")
            {
                if (existing != null)
                {
                    using var service = new ServiceController(Name);
                    if (service.Status is not (ServiceControllerStatus.Stopped or ServiceControllerStatus.StopPending))
                        service.Stop();
                    service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(12));
                    if (command == "--remove-power") Sc("delete", Name);
                }
                if (command == "--remove-power") Registry.LocalMachine.DeleteSubKeyTree(KeyPath, false);
                return 0;
            }

            if (command != "--pair-power" || !Environment.UserInteractive ||
                !string.Equals(ServicePath, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase) ||
                !TrustedInstallation()) return 1;
            using var pairing = Process.Start(new ProcessStartInfo(PairingPath, "--pair-power")
                { WorkingDirectory = Path.GetDirectoryName(PairingPath)!, UseShellExecute = false });
            if (pairing == null) return 1;
            pairing.WaitForExit();
            return pairing.ExitCode;
        }
        catch (Exception) { return 1; }
    }


    private static void Sc(params string[] arguments)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException();
        if (!process.WaitForExit(15000) || process.ExitCode != 0) throw new InvalidOperationException();
    }

    // The installer accepts a single paste from the HA card. This is plain
    // text, never a URL containing a secret, a process argument or a setting.
    internal static (string Server, string Code)? ParseSetupData(string input)
    {
        if (input.Length > 2048 ||
            input.Trim().Split(' ') is not ["HA-POWER-1", var server, var code] ||
            !PrivateClient.IsHex(code, 32) ||
            !Uri.TryCreate(server, UriKind.Absolute, out var origin) ||
            origin.Scheme != Uri.UriSchemeHttps || origin.UserInfo.Length != 0 ||
            server != origin.GetLeftPart(UriPartial.Authority) ||
            server.Any(c => c <= ' ' || c >= 127 || c is '\\' or '@' or '%' or '?' or '#'))
            return null;
        return (server, code);
    }

    internal static async Task PairAsync(string server, string code, bool replace, CancellationToken stop)
    {
        var endpoint = PrivateClient.Endpoint(server);
        if (!PrivateClient.IsHex(code, 32)) throw new ArgumentException(nameof(code));
        using var client = new PrivateClient();
        var reply = await client.ConnectAsync(endpoint, new { type = "pair_power", code }, () => { }, stop);
        var secret = reply.GetProperty("credential").GetString() ?? "";
        if (!PrivateClient.IsHex(secret, 64)) throw new InvalidDataException();
        await Task.Run(() => Install(server, secret, replace));
    }

    private static void Install(string server, string credential, bool replace)
    {
        var blob = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(new[] { server, credential }),
            null, DataProtectionScope.LocalMachine);
        if (!replace)
            Sc("create", Name, "binPath=", $"\"{ServicePath}\" --power-service",
                "obj=", @"NT AUTHORITY\LocalService", "start=", "auto", "DisplayName=", "UmbralBridge · Power");
        byte[]? previous = null;
        bool wrote = false;
        try
        {
            if (!replace) Sc("sidtype", Name, "unrestricted");
            var sid = (SecurityIdentifier)new NTAccount(@"NT SERVICE\" + Name).Translate(typeof(SecurityIdentifier));
            var security = new RegistrySecurity();
            security.SetAccessRuleProtection(true, false);
            foreach (var owner in new[] { WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.LocalSystemSid })
                security.AddAccessRule(new RegistryAccessRule(new SecurityIdentifier(owner, null),
                    RegistryRights.FullControl, AccessControlType.Allow));
            security.AddAccessRule(new RegistryAccessRule(sid, RegistryRights.ReadKey, AccessControlType.Allow));
            // Machine DPAPI alone is not an access boundary. Only this service SID,
            // administrators and SYSTEM can read the protected registry value.
            using var created = Registry.LocalMachine.CreateSubKey(KeyPath, RegistryKeyPermissionCheck.ReadWriteSubTree,
                RegistryOptions.None, security);
            using var key = Registry.LocalMachine.OpenSubKey(KeyPath, RegistryKeyPermissionCheck.ReadWriteSubTree,
                RegistryRights.ReadKey | RegistryRights.SetValue | RegistryRights.ChangePermissions)
                ?? throw new UnauthorizedAccessException();
            key.SetAccessControl(security);
            previous = key.GetValue(ValueName) as byte[];
            key.SetValue(ValueName, blob, RegistryValueKind.Binary);
            wrote = true;
            using var service = new ServiceController(Name);
            service.Start();
            service.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(12));
        }
        catch
        {
            if (wrote && previous != null)
            {
                using var key = Registry.LocalMachine.OpenSubKey(KeyPath, true);
                key?.SetValue(ValueName, previous, RegistryValueKind.Binary);
            }
            if (!replace) Run("--remove-power");
            throw;
        }
    }

    internal static (Uri Endpoint, string Credential) Load()
    {
        using var key = Registry.LocalMachine.OpenSubKey(KeyPath);
        if (key?.GetValue(ValueName) is not byte[] blob) throw new InvalidDataException();
        var data = JsonSerializer.Deserialize<string[]>(ProtectedData.Unprotect(blob, null, DataProtectionScope.LocalMachine));
        if (data is not [string server, string secret] || !PrivateClient.IsHex(secret, 64)) throw new InvalidDataException();
        return (PrivateClient.Endpoint(server), secret);
    }
}
