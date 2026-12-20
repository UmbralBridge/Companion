using Microsoft.UI.Xaml;
using System.Diagnostics;
using UmbralBridge.Companion.Runtime;
using UmbralBridge.Companion.PrivateAccess;
using Microsoft.Win32;

namespace UmbralBridge.WinUI;

public partial class App : Application
{
    private MainWindow? window;
    private Window? pairing;
    private Window? accessError;
    private Mutex? single;
    private readonly List<(EventWaitHandle Handle, RegisteredWaitHandle Registration)> events = [];

    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var argv = Environment.GetCommandLineArgs().Skip(1).ToArray();
        if (argv is ["--pair-power"])
        {
            Environment.ExitCode = 1;
            try { pairing = PowerWindow.CreateInstalled(); pairing.Activate(); }
            catch (Exception) { Exit(); }
            return;
        }
        if (argv is ["--check-ui"])
        {
            string temp = Directory.CreateTempSubdirectory("UmbralBridge-Preview-").FullName;
            window = new MainWindow(temp, "Checks\\" + Guid.NewGuid().ToString("N"));
            window.Activate();
            window.CheckPreview(temp);
            return;
        }

        var login = argv.Contains(StartupManager.LoginArgument, StringComparer.OrdinalIgnoreCase);
        var open = argv.Contains("--open-window", StringComparer.OrdinalIgnoreCase);
        var helper = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "UmbralBridge.exe"));
        if (!HasAccess(helper))
        {
            Environment.ExitCode = 1;
            if (login) Exit();
            else
            {
                accessError = new Window
                {
                    Title = "UmbralBridge",
                    Content = new Microsoft.UI.Xaml.Controls.TextBlock
                    {
                        Margin = new Thickness(24), TextWrapping = TextWrapping.Wrap,
                        Text = "No se pudo verificar el acceso. Comprueba la instalación y los permisos de esta cuenta."
                    }
                };
                accessError.Activate();
            }
            return;
        }

        single = new Mutex(true, @"Local\UmbralBridge", out bool first);
        if (!first)
        {
            if (!login && EventWaitHandle.TryOpenExisting(@"Local\UmbralBridge.Show", out var show))
                using (show) show.Set();
            single.Dispose();
            Exit();
            return;
        }

        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UmbralBridge");
        bool preview = false;
        try
        {
            using var classic = Registry.CurrentUser.OpenSubKey(PrivateProfile.Path);
            using var oldPreview = Registry.CurrentUser.OpenSubKey(MainWindow.CredentialRoot + "Preview");
            var choice = Registry.GetValue(@"HKEY_CURRENT_USER\Software\UmbralBridge\WinUI3", "SelectedProfile", null);
            preview = choice is "Preview" || (choice == null && classic == null &&
                (oldPreview != null || File.Exists(Path.Combine(root, "WinUI-Preview", "preferences.v1.dat"))));
        }
        catch (Exception) { /* Default to the original private profile. */ }
        window = new MainWindow(root, preview ? "Preview" : "Private");
        Watch(@"Local\UmbralBridge.Exit", window.ExitForInstaller);
        Watch(@"Local\UmbralBridge.Show", window.ShowWindow);
        window.Closed += (_, _) =>
        {
            foreach (var pair in events) { pair.Registration.Unregister(null); pair.Handle.Dispose(); }
            single.ReleaseMutex();
            single.Dispose();
        };
        window.StartDesktop(login, open);
    }

    private static bool HasAccess(string helper)
    {
        try
        {
            using var access = Process.Start(new ProcessStartInfo(helper, "--check-private-access") { UseShellExecute = false });
            return access != null && access.WaitForExit(15000) && access.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    private void Watch(string name, Action callback)
    {
        var handle = new EventWaitHandle(false, EventResetMode.AutoReset, name);
        var queue = window!.DispatcherQueue;
        events.Add((handle, ThreadPool.RegisterWaitForSingleObject(handle,
            (_, _) => queue.TryEnqueue(() => callback()), null, Timeout.Infinite, false)));
    }
}
