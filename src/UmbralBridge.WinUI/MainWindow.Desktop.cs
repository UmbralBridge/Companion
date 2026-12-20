using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Win32;
using UmbralBridge.Companion.Localization;
using UmbralBridge.Companion.PrivateAccess;
using UmbralBridge.Companion.Runtime;


namespace UmbralBridge.WinUI;

public sealed partial class MainWindow
{
    private readonly bool checking;
    private readonly string dataRoot;
    private NativeTray? tray;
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
#if UMBRAL_ADAPTERS
        Revoke();
        RenderAdapter();
#endif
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
        tray = new NativeTray(this, Root, EndSession, ShowWindow, () => { ShowWindow(); RequestExit(); });
        if (!checking)
        {
            sessionEnd.Start();
            updateTimer.Tick += CheckInBackground;
            updateTimer.Start();
            CheckInBackground(null, null);
        }
        Closed += (_, _) => { updateTimer.Stop(); sessionEnd.Dispose(); tray.Dispose(); };
        if (!tray.Visible || !StartupManager.StartInTray(login, false, open) || readFailed || credentialError) Activate();
        else AppWindow.Hide();
        if (canResume && paired && !readFailed && !credentialError) _ = StartSessionAsync();
    }

    private readonly SessionEndMonitor sessionEnd = new();
    private void EndSession(bool confirmed, uint flags)
    {
        if (!confirmed) { sessionEnd.Cancel(DateTime.UtcNow); return; }
        allowClose = true;
        client?.Disconnect(sessionEnd.Confirm(flags));
        session?.Cancel();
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
