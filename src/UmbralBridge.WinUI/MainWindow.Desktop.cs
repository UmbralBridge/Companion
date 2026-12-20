using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Win32;
using UmbralBridge.Companion.Localization;
using UmbralBridge.Companion.PrivateAccess;
using UmbralBridge.Companion.Runtime;
using Forms = System.Windows.Forms;

namespace UmbralBridge.WinUI;

public sealed partial class MainWindow
{
    private readonly bool checking;
    private readonly string dataRoot;
    private Forms.NotifyIcon? tray;
    private System.Drawing.Icon? icon;
    private bool canResume;
    private bool startupAvailable;
    private int activeProfile;

    internal static PreviewSettings ImportProfile(PrivateProfile source, string language, bool startup)
    {
        var prefs = source.ReadPreferences();
        return new(language, startup, prefs.Minutes, prefs.Music, prefs.AudioFallback, source.IncludeBetas,
            ElementTheme.Default, source.ReadRules());
    }

    private void LoadProfile(string name)
    {
        ready = false;
        activeProfile = name == "Preview" ? 1 : 0;
        ProfileChoice.SelectedIndex = activeProfile;
        ProfileChoice.Visibility = checking ? Visibility.Collapsed : Visibility.Visible;
        credentials = new PrivateProfile(name == "Private" ? PrivateProfile.Path : CredentialRoot + name);
        profile = new PreviewProfile(checking ? dataRoot :
            Path.Combine(dataRoot, activeProfile == 1 ? "WinUI-Preview" : "WinUI-Private"));
        bool startup = false;
        startupAvailable = false;
        if (!checking)
        {
            try { startup = StartupManager.IsEnabled(); startupAvailable = true; }
            catch (Exception) { Startup.IsEnabled = false; }
        }
        saved = PreviewSettings.Default;
        readFailed = false;
        statusKey = "Private.Disconnected";
        canResume = false;
        try
        {
            if (!checking && activeProfile == 0 && !profile.Exists)
            {
                using var key = Registry.CurrentUser.OpenSubKey(PrivateProfile.Path);
                if (key != null)
                    saved = ImportProfile(credentials, key.GetValue("Language") as string ?? Strings.SystemLanguage, startup);
                if (!languages.Contains(saved.Language)) saved = saved with { Language = Strings.SystemLanguage };
                saved.Validate();
            }
            else saved = profile.Load();
            if (!checking) saved = saved with { Startup = startup };
            canResume = !checking && credentials.HasCredential && credentials.Remember;
        }
        catch (Exception) { readFailed = true; }
        PairingCode.Password = "";
        ApplySettings(saved);
        RestoreConnection();
        ready = true;
        Changed();
    }

    private void SelectProfile(object sender, SelectionChangedEventArgs args)
    {
        if (!ready || checking || ProfileChoice.SelectedIndex == activeProfile) return;
        if (session != null || HasPendingChanges() || updating)
        {
            ProfileChoice.SelectedIndex = activeProfile;
            Status.Text = PreviewText("Desconecta y guarda antes de cambiar.", "Disconnect and save before switching.");
            return;
        }
        var name = ProfileChoice.SelectedIndex == 1 ? "Preview" : "Private";
        try { Registry.SetValue(@"HKEY_CURRENT_USER\Software\UmbralBridge\WinUI3", "SelectedProfile", name); }
        catch (Exception) { ProfileChoice.SelectedIndex = activeProfile; Status.Text = Strings.Get("Private.StorageError"); return; }
        LoadProfile(name);
    }

    private void Persist(PreviewSettings draft)
    {
        bool change = startupAvailable && draft.Startup != saved.Startup;
        if (change) StartupManager.SetEnabled(draft.Startup, privateLogin: true);
        try { profile.Save(draft); }
        catch
        {
            if (change) StartupManager.SetEnabled(saved.Startup, privateLogin: true);
            throw;
        }
    }

    internal void StartDesktop(bool login, bool open)
    {
        using var stream = typeof(MainWindow).Assembly.GetManifestResourceStream("Tray.ico")!;
        icon = new System.Drawing.Icon(stream, 32, 32);
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(Strings.Get("Tray.Open"), null, (_, _) => ShowWindow());
        menu.Items.Add(Strings.Get("Tray.Exit"), null, (_, _) =>
        {
            ShowWindow();
            RequestExit();
        });
        tray = new Forms.NotifyIcon { Icon = icon, Text = "UmbralBridge", ContextMenuStrip = menu, Visible = true };
        tray.DoubleClick += (_, _) => ShowWindow();
        Closed += (_, _) =>
        {
            tray.Visible = false;
            tray.Dispose();
            menu.Dispose();
            icon.Dispose();
        };
        if (!login || open || readFailed || credentialError) Activate();
        else AppWindow.Hide();
        if (canResume && paired && !readFailed && !credentialError) _ = StartSessionAsync();
    }

    internal void ShowWindow()
    {
        if (closed) return;
        AppWindow.Show();
        if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter p &&
            p.State == Microsoft.UI.Windowing.OverlappedPresenterState.Minimized) p.Restore();
        Activate();
    }

    internal void ExitForInstaller()
    {
        if (closed) return;
        allowClose = true;
        Close();
    }
}
