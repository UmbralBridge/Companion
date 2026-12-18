using System.Diagnostics;
using UmbralBridge.Companion.Configuration;
using UmbralBridge.Companion.Localization;
using UmbralBridge.Companion.Runtime;

namespace UmbralBridge.Companion.PrivateAccess;

internal sealed class PrivateForm : BrandedForm
{
    private readonly TextBox _server = new() { Text = "https://", Dock = DockStyle.Top };
    private bool _includeBetas;
    private readonly TextBox _code = new() { UseSystemPasswordChar = true, Dock = DockStyle.Top };
    private readonly Button _connect = new ShellButton() { Tag = "primary", Text = Strings.Get("Private.Connect"), AutoSize = true };
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(430, 0), Text = Strings.Get("Private.Disconnected") };
    private readonly Label _codeLabel = new() { Text = Strings.Get("Private.Code"), AutoSize = true };
    private readonly Label _hint = new() { Text = Strings.Get("Private.Hint"), AutoSize = true };
    private readonly PrivateProfile _profile = new();
    private readonly CheckBox _remember = new ShellCheck() { Text = Strings.Get("Private.Remember"), AutoSize = true, MaximumSize = new Size(430, 0) };
    private readonly Button _forget = new ShellButton() { Tag = "remove", Text = Strings.Get("Private.Forget"), AutoSize = true, Enabled = false };
    private string? _savedServer;
    private CancellationTokenSource? _stop;
    private PrivateClient? _client;
    private readonly SessionEndMonitor _sessionEnd = new();

    private const string LanguageKey = @"HKEY_CURRENT_USER\Software\UmbralBridge\Private";
    internal static string PreferredLanguage =>
        Microsoft.Win32.Registry.GetValue(LanguageKey, "Language", null) as string ?? Strings.SystemLanguage;

    private bool _exiting;

    internal static bool StartInTray(bool login, bool reconnect, bool openWindow) =>
        !openWindow && (login || reconnect);

    internal static bool HideOnClose(CloseReason reason, bool exiting) =>
        !exiting && reason == CloseReason.UserClosing;

    public PrivateForm(bool login = false, bool openWindow = false)
    {
        Text = "UmbralBridge · " + Strings.Get("Private.Title");
        Font = new Font("Segoe UI", 10f);
        var scale = DeviceDpi / 96f;
        int Dp(int value) => (int)Math.Round(value * scale);
        var screen = Screen.FromControl(this).WorkingArea;
        ClientSize = new Size(Math.Min(Dp(900), screen.Width - Dp(32)), Math.Min(Dp(690), screen.Height - Dp(72)));
        MinimumSize = new Size(Math.Min(Width, Dp(715)), Math.Min(Height, Dp(480)));
        StartPosition = FormStartPosition.CenterScreen;
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(Dp(14))
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        TableLayoutPanel Bar(Control left, Button right)
        {
            var bar = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill, AutoSize = true, Margin = Padding.Empty };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            left.Anchor = AnchorStyles.Left;
            left.Margin = Padding.Empty;
            right.Margin = new Padding(Dp(8), 0, 0, 0);
            right.Padding = new Padding(Dp(8), Dp(3), Dp(8), Dp(3));
            bar.Controls.Add(left);
            bar.Controls.Add(right);
            return bar;
        }

        var shell = new SettingsShell(Dp);
        TableLayoutPanel Page(string title)
        {
            var page = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            var panel = new TableLayoutPanel
            {
                Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Padding = new Padding(Dp(16), Dp(12), Dp(16), Dp(16))
            };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            panel.ControlAdded += (_, args) =>
            {
                if (args.Control is not { } control) return;
                control.Margin = new Padding(0, Dp(4), 0, Dp(control is Label ? 2 : 8));
                if (control is Label or CheckBox or FlowLayoutPanel)
                {
                    void FitWidth() => control.MaximumSize = new Size(Math.Max(Dp(120), panel.ClientSize.Width - panel.Padding.Horizontal), 0);
                    EventHandler resized = (_, _) => FitWidth();
                    panel.ClientSizeChanged += resized;
                    control.Disposed += (_, _) => panel.ClientSizeChanged -= resized;
                    FitWidth();
                }
                if (control is Button) control.Padding = new Padding(Dp(5), Dp(2), Dp(5), Dp(2));
            };
            page.Controls.Add(panel);
            shell.AddPage(title, page);
            return panel;
        }

        var connection = Page("ConnectionTab");
        var fields = Page("PreferencesTab");
        var updates = Page("UpdatesTab");
        var languages = new[] { Strings.SystemLanguage }.Concat(Strings.AvailableLanguages).ToArray();
        var language = new ShellCombo { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
        foreach (var code in languages)
            language.Items.Add(code == Strings.SystemLanguage ? Strings.Get("General.SystemLanguage") : Strings.GetDisplayName(code));
        language.SelectedIndex = Math.Max(0, Array.IndexOf(languages, PreferredLanguage));
        connection.Controls.Add(new Label { Text = Strings.Get("Private.Server"), AutoSize = true });
        connection.Controls.Add(new ShellField(_server));
        connection.Controls.Add(_codeLabel);
        connection.Controls.Add(new ShellField(_code));
        connection.Controls.Add(_remember);
        connection.Controls.Add(_hint);
        connection.Controls.Add(_forget);
        fields.Controls.Add(new Label { Text = Strings.Get("General.Language"), AutoSize = true });
        fields.Controls.Add(language);
        var startup = new ShellCheck { Text = Strings.Get("General.AutoStart"), AutoSize = true };
        try { startup.Checked = StartupManager.IsEnabled(); }
        catch (Exception) { startup.Enabled = false; _status.Text = Strings.Get("Private.StartupError"); }
        fields.Controls.Add(startup);
        _forget.Click += (_, _) => ForgetConnection();
        var hold = new ShellCheck { Text = Strings.Get("Private.Hold"), AutoSize = true };
        var music = new ShellCheck { Text = Strings.Get("Private.Music"), AutoSize = true, Checked = true };
        var fallback = new ShellCheck { Text = Strings.Get("Private.AudioFallback"), AutoSize = true };
        var minutes = new NumericUpDown { Minimum = 1, Maximum = 240, Value = 5 };
        var betas = new ShellCheck { AutoSize = true, Text = Strings.Get("Private.IncludeBetas") };
        bool reconnect = false;
        try
        {
            var preferences = _profile.ReadPreferences();
            music.Checked = preferences.Music;
            fallback.Checked = preferences.AudioFallback;
            minutes.Value = preferences.Minutes;
            betas.Checked = _includeBetas = _profile.IncludeBetas;
            _remember.Checked = _profile.Remember;
            if (_profile.SavedServer is string saved)
            {
                _server.Text = saved;
                _forget.Enabled = true;
                if (_profile.HasCredential)
                {
                    _savedServer = saved;
                    reconnect = _remember.Checked;
                    UpdateCodeHint();
                }
            }
        }
        catch (Exception)
        {
            _forget.Enabled = true;
            _status.Text = Strings.Get("Private.StorageError");
        }

        _server.TextChanged += (_, _) => UpdateCodeHint();
        fields.Controls.Add(new Label { Text = Strings.Get("Private.Idle"), AutoSize = true });
        fields.Controls.Add(minutes);
        fields.Controls.Add(music);
        fields.Controls.Add(fallback);
        updates.Controls.Add(new Label { AutoSize = true, Text = Strings.Get("Private.Version") + " " + CompanionSettings.GetSoftwareVersion() });
        updates.Controls.Add(betas);
        PrivateRules rules;
        try { rules = _profile.ReadRules(); }
        catch (Exception)
        {
            rules = PrivateRules.Default with { SendWindow = false, SendMedia = false };
            reconnect = false;
            _status.Text = Strings.Get("Private.StorageError");
        }
        var editRules = new ShellButton { Text = Strings.Get("Private.Rules"), AutoSize = true };
        editRules.Click += (_, _) =>
        {
            using var dialog = new PrivateRulesForm(rules);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                _profile.SaveRules(dialog.Result);
                rules = dialog.Result;
            }
            catch (Exception) { MessageBox.Show(this, Strings.Get("Private.StorageError"), Text); }
        };
        var save = new ShellButton { Tag = "primary", AutoSize = true, Text = Strings.Get("Private.SaveSettings") };
        fields.Controls.Add(hold);
        fields.Controls.Add(editRules);
        var feedback = new Label { AutoSize = true, MaximumSize = new Size(Dp(270), 0) };
        _status.MaximumSize = new Size(Dp(310), 0);
        var refreshUpdates = AddUpdateCheck(updates, betas, save);
        root.Controls.Add(Bar(_status, _connect), 0, 0);
        root.Controls.Add(shell.Content, 0, 1);
        root.Controls.Add(Bar(feedback, save), 0, 2);
        Controls.Add(root);
        Controls.Add(shell.Navigation);
        shell.SelectPage("ConnectionTab");
        ApplyTheme(ReadDark("AppsUseLightTheme"));

        PrivateProfile.Settings Draft() => new(_server.Text.Trim(), languages[language.SelectedIndex],
            startup.Checked, _remember.Checked, (int)minutes.Value, music.Checked, betas.Checked, fallback.Checked);
        var applied = Draft();
        void Edited(object? sender, EventArgs args) =>
            feedback.Text = Draft() == applied ? "" : Strings.Get("Private.Unsaved");
        language.SelectedIndexChanged += Edited;
        _server.TextChanged += Edited;
        startup.CheckedChanged += Edited;
        _remember.CheckedChanged += Edited;
        minutes.ValueChanged += Edited;
        music.CheckedChanged += Edited;
        fallback.CheckedChanged += Edited;
        betas.CheckedChanged += Edited;
        _forget.Click += (_, _) =>
        {
            if (!_forget.Enabled)
            {
                applied = applied with { Server = _server.Text, Remember = false };
                Edited(null, EventArgs.Empty);
            }
        };

        save.Click += (_, _) =>
        {
            var next = Draft();
            var remove = _savedServer is not null && !next.Remember;
            if (remove && MessageBox.Show(this, Strings.Get("Private.ConfirmRemove"), Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            bool startupFailed = false;
            try
            {
                _profile.SaveSettings(next, applied.Startup, enabled =>
                {
                    try { StartupManager.SetEnabled(enabled, privateLogin: true); }
                    catch { startupFailed = true; throw; }
                });
                var restart = applied.Language != next.Language;
                var refresh = applied.Betas != next.Betas;
                applied = next;
                _includeBetas = next.Betas;
                _server.Text = next.Server;
                if (_stop is null) _forget.Enabled = next.Server is not ("" or "https://");
                if (_savedServer is not null) _savedServer = remove ? null : next.Server;
                UpdateCodeHint();
                feedback.Text = Strings.Get(remove ? "Private.CredentialRemoved" : "Private.SettingsSaved");
                if (restart) MessageBox.Show(this, Strings.Get("Msg.RestartRequired"), AppIdentity.DisplayName);
                if (refresh) refreshUpdates();
            }
            catch (Exception) when (startupFailed) { feedback.Text = Strings.Get("Private.StartupError"); }
            catch (Exception ex) when (ex is ArgumentException or UriFormatException)
            {
                feedback.Text = Strings.Get("Private.UrlInvalid");
            }
            catch (InvalidOperationException) { feedback.Text = Strings.Get("Private.UrlPaired"); }
            catch (Exception) { feedback.Text = Strings.Get("Private.StorageError"); }
        };
        (bool Hold, bool Music, bool AudioFallback, int Minutes, PrivateRules Rules) Settings() => (hold.Checked, applied.Music, applied.AudioFallback, applied.Minutes, rules);
        _connect.Click += (_, _) =>
        {
            if (_stop is null && Draft() != applied)
            {
                feedback.Text = Strings.Get("Private.Unsaved");
                return;
            }
            Connect(Settings);
        };
        var tray = CreatePrivateTray();
        if (tray is not null && StartInTray(login, reconnect, openWindow))
        {
            ShowInTaskbar = false;
            Opacity = 0;
            Shown += (_, _) =>
            {
                Hide();
                Opacity = 1;
            };
        }
        if (reconnect) Shown += (_, _) => Connect(Settings);
        Disposed += (_, _) => _sessionEnd.Dispose();
        _sessionEnd.Start();
        FormClosing += (_, args) =>
        {
            // WinForms raises FormClosing during WM_QUERYENDSESSION, before confirmation.
            if (args.CloseReason == CloseReason.WindowsShutDown) return;
            if (tray is not null && HideOnClose(args.CloseReason, _exiting))
            {
                args.Cancel = true;
                Hide();
                return;
            }
            _client?.Disconnect(_exiting ? "manual" : "unknown");
            _stop?.Cancel();
        };
    }



    protected override void WndProc(ref Message message)
    {
        const int wmEndSession = 0x0016;
        if (message.Msg == wmEndSession)
        {
            if (message.WParam == IntPtr.Zero)
                _sessionEnd.Cancel(DateTime.UtcNow);
            else
            {
                _client?.Disconnect(_sessionEnd.Confirm(unchecked((uint)message.LParam)));
                _stop?.Cancel();
            }
        }
        base.WndProc(ref message);
    }

    private void ExitClient()
    {
        _exiting = true;
        Close();
    }

    private NotifyIcon? CreatePrivateTray()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(Strings.Get("Tray.Open"), null, (_, _) => RestoreWindow());
        menu.Items.Add(Strings.Get("Tray.Exit"), null, (_, _) => ExitClient());
        var tray = new NotifyIcon { Text = Text, ContextMenuStrip = menu };
        AttachTray(tray);
        tray.Visible = true;
        tray.DoubleClick += (_, _) => RestoreWindow();
        Resize += (_, _) =>
        {
            if (WindowState == FormWindowState.Minimized) Hide();
        };
        Disposed += (_, _) =>
        {
            tray.Dispose();
            menu.Dispose();
        };
        return tray;
    }

    private void RestoreWindow()
    {
        ShowInTaskbar = true;
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    private void UpdateCodeHint() =>
        _code.PlaceholderText = _savedServer == _server.Text.Trim() ? Strings.Get("Private.Saved") : string.Empty;

    private void ForgetConnection()
    {
        try
        {
            _profile.Forget();
            _savedServer = null;
            _forget.Enabled = false;
            _remember.Checked = false;
            _code.Clear();
            _code.PlaceholderText = string.Empty;
            _server.Text = "https://";
            _status.Text = Strings.Get("Private.Forgotten");
        }
        catch (Exception)
        {
            _remember.Checked = true;
            _status.Text = Strings.Get("Private.StorageError");
        }
    }

    private Action AddUpdateCheck(TableLayoutPanel fields, CheckBox betas, Button save)
    {
        var check = new ShellButton { AutoSize = true, Text = Strings.Get("About.CheckUpdates") };
        var download = new ShellButton { Tag = "primary", AutoSize = true, Visible = false, Text = Strings.Get("About.UpdateDownload") };
        var result = new Label { AutoSize = true, MaximumSize = new Size(430, 0) };
        AppUpdateState? candidate = null;
        CancellationTokenSource? transfer = null;
        var timer = new System.Windows.Forms.Timer { Interval = (int)TimeSpan.FromHours(12).TotalMilliseconds };
        var actions = new FlowLayoutPanel { AutoSize = true, MaximumSize = new Size(440, 0) };
        actions.Controls.AddRange([check, download]);
        fields.Controls.Add(actions);
        fields.Controls.Add(result);
        var notes = new LinkLabel { AutoSize = true, Text = Strings.Get("About.UpdateReleaseNotesLink") };
        fields.Controls.Add(notes);
        notes.LinkClicked += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(AppUpdateService.ReleasesPage) { UseShellExecute = true }); }
            catch (Exception) { result.Text = AppUpdateService.ReleasesPage; }
        };
        download.Click += Download;
        FormClosing += (_, _) => transfer?.Cancel();
        check.Click += Check;
        Shown += Check;
        timer.Tick += Check;
        timer.Start();
        Disposed += (_, _) => timer.Dispose();

        return () => Check(null, EventArgs.Empty);

        async void Check(object? sender, EventArgs args)
        {
            if (!check.Enabled) return;
            betas.Enabled = check.Enabled = false;
            download.Visible = false;
            candidate = null;
            result.Text = Strings.Get("About.CheckingUpdates");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var channel = _includeBetas;
            var update = await AppUpdateService.CheckAsync(CompanionSettings.GetSoftwareVersion(), includePrereleases: channel, cancellationToken: timeout.Token);
            if (IsDisposed || Disposing) return;
            betas.Enabled = check.Enabled = true;
            if (channel != _includeBetas)
            {
                Check(null, EventArgs.Empty);
                return;
            }
            result.Text = update.Error is not null ? Strings.Get("About.UpdateCheckFailed")
                : update.ReleaseUrl == AppUpdateService.ReleasesPage ? Strings.Get("About.NoReleasesYet")
                : string.Format(Strings.Get(update.UpdateAvailable ? "About.UpdateHeading" : "About.NoUpdates"), update.LatestVersion);
            if (!update.UpdateAvailable) return;
            if (PrivateUpdate.BlockReason(update, _includeBetas) is string reason)
            {
                result.Text += Environment.NewLine + Strings.Get(reason);
                return;
            }
            candidate = update;
            download.Visible = true;
        }

        async void Download(object? sender, EventArgs args)
        {
            if (transfer is not null)
            {
                transfer.Cancel();
                return;
            }
            if (candidate is not { } update || PrivateUpdate.BlockReason(update, _includeBetas) is not null) return;
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(15));
            transfer = timeout;
            save.Enabled = betas.Enabled = check.Enabled = false;
            download.Text = Strings.Get("Private.Cancel");
            result.Text = Strings.Get("Private.Verifying");
            DirectoryInfo? staging = null;
            string? path = null;
            bool launched = false;
            try
            {
                staging = Directory.CreateTempSubdirectory("UmbralBridge-");
                var verified = await AppUpdateService.DownloadVerifiedAsync(update, staging.FullName, null, timeout.Token);
                path = verified.Path;
                timeout.Token.ThrowIfCancellationRequested();
                RestoreWindow();
                if (MessageBox.Show(this, string.Format(Strings.Get("Private.InstallPrompt"), update.LatestVersion),
                    AppIdentity.DisplayName, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                {
                    result.Text = Strings.Get("Private.Cancelled");
                    return;
                }
                await PrivateUpdate.LaunchVerifiedAsync(path, verified.Release, PrivateUpdate.Launch, timeout.Token);
                launched = true;
                ExitClient();
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested)
            {
                if (!IsDisposed) result.Text = Strings.Get("Private.Cancelled");
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                if (!IsDisposed) result.Text = Strings.Get("Private.Cancelled");
            }
            catch (Exception)
            {
                if (!IsDisposed) result.Text = Strings.Get("Private.InstallFailed");
            }
            finally
            {
                transfer = null;
                if (!launched)
                {
                    try
                    {
                        if (path is not null) File.Delete(path);
                        staging?.Delete();
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                if (!IsDisposed)
                {
                    save.Enabled = betas.Enabled = check.Enabled = true;
                    download.Text = Strings.Get("About.UpdateDownload");
                }
            }
        }
    }

    private async void Connect(Func<(bool Hold, bool Music, bool AudioFallback, int Minutes, PrivateRules Rules)> settings)
    {
        if (_stop is not null)
        {
            _client?.Disconnect("manual");
            _stop.Cancel();
            return;
        }
        using var stop = new CancellationTokenSource();
        _stop = stop;
        var hasSaved = _forget.Enabled;
        var usingSaved = false;
        _server.Enabled = _code.Enabled = _remember.Enabled = _forget.Enabled = false;
        _code.Visible = _codeLabel.Visible = false;
        _forget.Visible = false;
        _hint.Text = Strings.Get("Private.PermissionsHint");
        _connect.Text = Strings.Get("Private.Stop");
        _status.Text = Strings.Get("Private.Wait");
        try
        {
            using var client = new PrivateClient();
            _client = client;
            var server = _server.Text.Trim();
            var code = _code.Text.Trim();
            _code.Clear();
            var credential = _remember.Checked && code.Length == 0
                ? _profile.TokenFor(server) ?? string.Empty : string.Empty;
            usingSaved = credential.Length > 0;
            if (code.Length == 0 && !usingSaved)
            {
                _status.Text = Strings.Get(_savedServer != null && _remember.Checked ? "Private.UrlPaired" : "Private.CodeRequired");
                return;
            }
            if (code.Length != 0 && !PrivateClient.IsHex(code, 32))
            {
                _status.Text = Strings.Get("Private.CodeRequired");
                return;
            }
            var storageFailed = false;
            void Save(string secret)
            {
                usingSaved = true;
                if (!_remember.Checked) return;
                try
                {
                    _profile.SaveConnection(server, secret);
                    _savedServer = server;
                    hasSaved = true;
                }
                catch (Exception) { storageFailed = true; }
            }
            void Report(bool online)
            {
                if (IsDisposed || stop.IsCancellationRequested) return;
                _status.Text = Strings.Get(online ? "Private.Sharing" : "Private.Retrying")
                    + (storageFailed ? " " + Strings.Get("Private.StorageError") : string.Empty);
            }
            var connection = client.RunAsync(server, credential, code, Save, Report, settings, stop.Token);
            code = string.Empty;
            await connection;
        }
        catch (Exception error)
        {
            if (!IsDisposed && !Disposing)
            {
                _status.Text = Strings.Get(stop.IsCancellationRequested ? "Private.Disconnected"
                    : PrivateClient.ErrorKey(error, usingSaved));
            }
        }
        finally
        {
            _client = null;
            _stop = null;
            if (!IsDisposed)
            {
                _server.Enabled = _code.Enabled = _remember.Enabled = true;
                _code.Visible = _codeLabel.Visible = _forget.Visible = true;
                _hint.Text = Strings.Get("Private.Hint");
                _forget.Enabled = hasSaved;
                UpdateCodeHint();
                _connect.Text = Strings.Get("Private.Connect");
            }
        }
    }
}
