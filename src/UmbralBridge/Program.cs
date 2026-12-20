using UmbralBridge.Companion.Configuration;
using UmbralBridge.Companion.Runtime;
using UmbralBridge.Companion.SystemService;
using UmbralBridge.Companion.Localization;

namespace UmbralBridge.Companion;

internal static class Program
{
    private const string ExitEventName = "Local\\UmbralBridge.Exit";

    [STAThread]
    private static void Main()
    {
        var args = Environment.GetCommandLineArgs().Skip(1).ToArray();
        if (args is ["--power-service"] or ["--stop-power"] or ["--remove-power"] or ["--pair-power"])
        {
            Environment.ExitCode = PowerService.PowerSetup.Run(args[0]);
            return;
        }
        if (args.Any(arg => string.Equals(arg, "--exit", StringComparison.OrdinalIgnoreCase)))
        {
            SignalExistingInstanceToExit();
            return;
        }

        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
        {
            if (args.Any(arg => string.Equals(arg, "--service", StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            MessageBox(0,
                $"{AppIdentity.DisplayName} requires Windows 10 version 2004 (build 19041) or newer. Windows 11 is recommended.",
                AppIdentity.DisplayName,
                16);
            return;
        }

        if (args.Any(arg => string.Equals(arg, "--service", StringComparison.OrdinalIgnoreCase)))
        {
            Environment.ExitCode = 1;
            return;
        }

        // The uninstaller: takes back what Windows notifications registered for this user.
        if (args.Any(arg => string.Equals(arg, "--unregister-notifications", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                Tray.ToastPresenter.Unregister();
            }
            catch
            {
                // Nothing was registered, or it is not ours to remove; either way, done.
            }

            return;
        }

        if (args is ["--check-private-access"])
        {
            Environment.ExitCode = SettingsAccess.CurrentUserCanUse(AppPaths.ConfigDirectoryPath) &&
                SettingsAccess.IsOfThePc(AppPaths.ConfigDirectoryPath) ? 0 : 1;
            return;
        }

        Strings.Language = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\UmbralBridge\Private", "Language", null) as string ?? Strings.SystemLanguage;

        // The legacy public transports remain disabled.
        if (IsMaintenance(args))
        {
            CompanionServiceManager.TryHandleCommandLine(args);
            return;
        }
        if (!IsPrivateLaunch(args))
        {
            Environment.ExitCode = 1;
            return;
        }

        var path = Path.Combine(AppContext.BaseDirectory, "WinUI", "UmbralBridge.WinUI.exe");
        if (!File.Exists(path))
        {
            Environment.ExitCode = 1;
            MessageBox(0, "UmbralBridge requires the WinUI folder. Reinstall the complete package.", AppIdentity.DisplayName, 16);
            return;
        }
        var start = new System.Diagnostics.ProcessStartInfo(path) { WorkingDirectory = Path.GetDirectoryName(path)! };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        System.Diagnostics.Process.Start(start)?.Dispose();
    }

    internal static bool IsPrivateLaunch(string[] args) => args.All(arg =>
        arg.ToLowerInvariant() is StartupManager.LoginArgument or "--private" or "--open-window" or "--quiet" or "--await-exit");

    internal static bool IsMaintenance(string[] args) =>
        args.Length > 0 && (args[0].ToLowerInvariant() is "--settings-access" or "--stop-service" or "--uninstall-service"
            || (args.Length > 1 && args[0].Equals("--kiosk", StringComparison.OrdinalIgnoreCase)
                && args[1].Equals("off", StringComparison.OrdinalIgnoreCase)));

    internal static TimeSpan Remaining(TimeSpan bound, TimeSpan spent)
    {
        var left = bound - spent;
        return left < TimeSpan.Zero ? TimeSpan.Zero : left;
    }

    private static void SignalExistingInstanceToExit()
    {
        try
        {
            if (EventWaitHandle.TryOpenExisting(ExitEventName, out var exitEvent))
            {
                using (exitEvent)
                {
                    exitEvent.Set();
                }
            }
        }
        catch
        {
            // Best-effort helper for installers and scripts.
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int MessageBox(nint owner, string message, string caption, uint style);
}
