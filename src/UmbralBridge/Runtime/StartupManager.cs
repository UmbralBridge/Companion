using Microsoft.Win32;


namespace UmbralBridge.Companion.Runtime;

internal static class StartupManager
{
    internal static bool StartInTray(bool login, bool reconnect, bool openWindow) =>
        !openWindow && (login || reconnect);

    internal static bool HideOnClose(bool exiting, bool trayAvailable) => !exiting && trayAvailable;

    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    internal const string LoginArgument = "--private-login";

    internal static bool MatchesRunValue(string value) =>
        string.Equals(value, BuildRunValue(), StringComparison.OrdinalIgnoreCase) ||
        string.Equals(value, BuildRunValue() + " " + LoginArgument, StringComparison.OrdinalIgnoreCase);

    public static bool IsEnabled()
    {
        using var runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        return runKey?.GetValue(AppIdentity.ExecutableName) is string value &&
            MatchesRunValue(value);
    }

    public static void SetEnabled(bool enabled, bool privateLogin = false)
    {
        using var runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true) ??
            Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);

        if (privateLogin && runKey.GetValue(AppIdentity.ExecutableName) is string previous && !MatchesRunValue(previous))
            throw new InvalidOperationException("Another installation owns this startup entry.");

        if (enabled)
        {
            var command = privateLogin ? BuildRunValue() + " " + LoginArgument : BuildRunValue();
            runKey.SetValue(AppIdentity.ExecutableName, command, RegistryValueKind.String);
        }
        else
        {
            runKey.DeleteValue(AppIdentity.ExecutableName, throwOnMissingValue: false);
        }
    }

    private static string BuildRunValue()
    {
#if WINUI_CLIENT
        var executablePath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "UmbralBridge.exe"));
#else
        var executablePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            executablePath = Path.Combine(AppContext.BaseDirectory, "UmbralBridge.exe");
        }

#endif
        return $"\"{executablePath}\"";
    }
}
