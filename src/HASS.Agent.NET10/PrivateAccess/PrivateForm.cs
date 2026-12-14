using System.Diagnostics;
using HASS.Agent.Companion.Configuration;
using HASS.Agent.Companion.Localization;
using HASS.Agent.Companion.Runtime;

namespace HASS.Agent.Companion.PrivateAccess;

internal sealed class PrivateForm : Form
{
    private readonly TextBox _server = new() { Text = "https://", Dock = DockStyle.Top };
    private readonly Button _saveUrl = new() { Text = Strings.Get("Private.SaveUrl"), AutoSize = true };
    private readonly TextBox _code = new() { UseSystemPasswordChar = true, Dock = DockStyle.Top };
    private readonly Button _connect = new() { Text = Strings.Get("Private.Connect"), AutoSize = true };
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(430, 0), Text = Strings.Get("Private.Hint") };
    private readonly PrivateProfile _profile = new();
    private readonly CheckBox _remember = new() { Text = Strings.Get("Private.Remember"), AutoSize = true, MaximumSize = new Size(430, 0) };
    private readonly Button _forget = new() { Text = Strings.Get("Private.Forget"), AutoSize = true, Enabled = false };
    private string? _savedServer;
    private CancellationTokenSource? _stop;

    private const string LanguageKey = @"HKEY_CURRENT_USER\Software\HASS.Agent.NET10\Private";
    internal static string PreferredLanguage =>
        Microsoft.Win32.Registry.GetValue(LanguageKey, "Language", null) as string ?? Strings.SystemLanguage;

    public PrivateForm(bool login = false)
    {
        Text = $"{AppIdentity.DisplayName} · {Strings.Get("Private.Title")}";
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        MaximizeBox = false;
        var fields = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Padding = new Padding(16) };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 450));
        var languages = new[] { Strings.SystemLanguage }.Concat(Strings.AvailableLanguages).ToArray();
        var language = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
        foreach (var code in languages)
            language.Items.Add(code == Strings.SystemLanguage ? Strings.Get("General.SystemLanguage") : Strings.GetDisplayName(code));
        language.SelectedIndex = Math.Max(0, Array.IndexOf(languages, PreferredLanguage));
        language.SelectionChangeCommitted += (_, _) =>
        {
            Microsoft.Win32.Registry.SetValue(LanguageKey, "Language", languages[language.SelectedIndex]);
            MessageBox.Show(this, Strings.Get("Msg.RestartRequired"), AppIdentity.DisplayName);
        };
        fields.Controls.Add(new Label { Text = Strings.Get("General.Language"), AutoSize = true });
        fields.Controls.Add(language);
        foreach (var (name, field) in new[] { ("Server", _server), ("Code", _code) })
        {
            fields.Controls.Add(new Label { Text = Strings.Get("Private." + name), AutoSize = true });
            if (field == _server)
            {
                var row = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 2 };
                row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                row.Controls.Add(_server);
                row.Controls.Add(_saveUrl);
                fields.Controls.Add(row);
                _saveUrl.Click += (_, _) => SaveUrl();
            }
            else fields.Controls.Add(field);
        }
        var startup = new CheckBox { Text = Strings.Get("General.AutoStart"), AutoSize = true };
        try { startup.Checked = StartupManager.IsEnabled(); }
        catch (Exception) { startup.Enabled = false; _status.Text = Strings.Get("Private.StartupError"); }
        startup.Click += (_, _) =>
        {
            try { StartupManager.SetEnabled(startup.Checked, privateLogin: true); }
            catch (Exception)
            {
                startup.Checked = !startup.Checked;
                MessageBox.Show(this, Strings.Get("Private.StartupError"), AppIdentity.DisplayName);
            }
        };
        fields.Controls.Add(startup);
        fields.Controls.Add(_remember);
        fields.Controls.Add(_forget);
        _forget.Click += (_, _) => ForgetConnection();
        var hold = new CheckBox { Text = Strings.Get("Private.Hold"), AutoSize = true };
        var music = new CheckBox { Text = Strings.Get("Private.Music"), AutoSize = true, Checked = true };
        var minutes = new NumericUpDown { Minimum = 1, Maximum = 240, Value = 5 };
        bool reconnect = false;
        try
        {
            var preferences = _profile.ReadPreferences();
            music.Checked = preferences.Music;
            minutes.Value = preferences.Minutes;
            if (_profile.SavedServer is string saved)
            {
                _server.Text = saved;
                _forget.Enabled = true;
                if (_profile.HasCredential)
                {
                    _savedServer = saved;
                    _remember.Checked = reconnect = true;
                    UpdateCodeHint();
                }
            }
        }
        catch (Exception)
        {
            _forget.Enabled = true;
            _status.Text = Strings.Get("Private.StorageError");
        }

        void SavePreferences(object? sender, EventArgs args)
        {
            try { _profile.SavePreferences((int)minutes.Value, music.Checked); }
            catch (Exception) { _status.Text = Strings.Get("Private.StorageError"); }
        }
        minutes.ValueChanged += SavePreferences;
        music.CheckedChanged += SavePreferences;
        _server.TextChanged += (_, _) => UpdateCodeHint();
        _remember.CheckedChanged += (_, _) =>
        {
            if (_remember.Checked || _savedServer is null) return;
            try
            {
                _profile.ForgetCredential();
                _savedServer = null;
                UpdateCodeHint();
                _status.Text = Strings.Get("Private.CredentialRemoved");
            }
            catch (Exception)
            {
                _remember.Checked = true;
                _status.Text = Strings.Get("Private.StorageError");
            }
        };
        fields.Controls.Add(new Label { Text = Strings.Get("Private.Idle"), AutoSize = true });
        fields.Controls.Add(minutes);
        fields.Controls.Add(music);
        fields.Controls.Add(hold);
        PrivateRules rules;
        try { rules = _profile.ReadRules(); }
        catch (Exception)
        {
            rules = PrivateRules.Default with { SendWindow = false, SendMedia = false };
            reconnect = false;
            _status.Text = Strings.Get("Private.StorageError");
        }
        var editRules = new Button { Text = Strings.Get("Private.Rules"), AutoSize = true };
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
        fields.Controls.Add(editRules);
        fields.Controls.Add(_connect);
        fields.Controls.Add(_status);
        AddUpdateCheck(fields);
        Controls.Add(fields);
        (bool Hold, bool Music, int Minutes, PrivateRules Rules) Settings() => (hold.Checked, music.Checked, (int)minutes.Value, rules);
        _connect.Click += (_, _) => Connect(Settings);
        var tray = CreatePrivateTray();
        if (login && tray is not null)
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
        FormClosing += (_, _) => _stop?.Cancel();
    }

    private NotifyIcon? CreatePrivateTray()
    {
        var icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        if (icon is null) return null;
        var menu = new ContextMenuStrip();
        menu.Items.Add(Strings.Get("Tray.Open"), null, (_, _) => RestoreWindow());
        menu.Items.Add(Strings.Get("Tray.Exit"), null, (_, _) => Close());
        var tray = new NotifyIcon { Icon = icon, Text = Text, ContextMenuStrip = menu, Visible = true };
        tray.DoubleClick += (_, _) => RestoreWindow();
        Resize += (_, _) =>
        {
            if (WindowState == FormWindowState.Minimized) Hide();
        };
        Disposed += (_, _) =>
        {
            tray.Dispose();
            menu.Dispose();
            icon.Dispose();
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

    private void SaveUrl()
    {
        var address = _server.Text.Trim();
        try
        {
            _profile.SaveServer(address);
            _server.Text = address;
            _forget.Enabled = true;
            if (_savedServer is not null) _savedServer = address;
            UpdateCodeHint();
            _status.Text = Strings.Get("Private.UrlSaved");
        }
        catch (Exception ex) when (ex is ArgumentException or UriFormatException)
        {
            _status.Text = Strings.Get("Private.UrlInvalid");
        }
        catch (InvalidOperationException) { _status.Text = Strings.Get("Private.UrlPaired"); }
        catch (Exception) { _status.Text = Strings.Get("Private.StorageError"); }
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

    private void AddUpdateCheck(TableLayoutPanel fields)
    {
        var check = new Button { AutoSize = true, Text = Strings.Get("About.CheckUpdates") };
        var download = new Button { AutoSize = true, Visible = false, Text = Strings.Get("About.UpdateDownload") };
        var result = new Label { AutoSize = true, MaximumSize = new Size(430, 0) };
        AppUpdateState? candidate = null;
        CancellationTokenSource? transfer = null;
        var timer = new System.Windows.Forms.Timer { Interval = (int)TimeSpan.FromHours(12).TotalMilliseconds };
        var actions = new FlowLayoutPanel { AutoSize = true, MaximumSize = new Size(440, 0) };
        actions.Controls.AddRange([check, download]);
        var betas = new CheckBox { AutoSize = true, Text = Strings.Get("Private.IncludeBetas") };
        try { betas.Checked = _profile.IncludeBetas; }
        catch (Exception) { _status.Text = Strings.Get("Private.StorageError"); }
        betas.Click += (_, _) =>
        {
            try { _profile.IncludeBetas = betas.Checked; }
            catch (Exception)
            {
                betas.Checked = !betas.Checked;
                result.Text = Strings.Get("Private.StorageError");
                return;
            }
            Check(betas, EventArgs.Empty);
        };
        fields.Controls.Add(betas);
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

        async void Check(object? sender, EventArgs args)
        {
            if (!check.Enabled) return;
            betas.Enabled = check.Enabled = false;
            download.Visible = false;
            candidate = null;
            result.Text = Strings.Get("About.CheckingUpdates");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var update = await AppUpdateService.CheckAsync(CompanionSettings.GetSoftwareVersion(), includePrereleases: betas.Checked, cancellationToken: timeout.Token);
            if (IsDisposed || Disposing) return;
            betas.Enabled = check.Enabled = true;
            result.Text = update.Error is not null ? Strings.Get("About.UpdateCheckFailed")
                : update.ReleaseUrl == AppUpdateService.ReleasesPage ? Strings.Get("About.NoReleasesYet")
                : string.Format(Strings.Get(update.UpdateAvailable ? "About.UpdateHeading" : "About.NoUpdates"), update.LatestVersion);
            if (!update.UpdateAvailable) return;
            if (PrivateUpdate.BlockReason(update, betas.Checked) is string reason)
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
            if (candidate is not { } update || PrivateUpdate.BlockReason(update, betas.Checked) is not null) return;
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(15));
            transfer = timeout;
            betas.Enabled = check.Enabled = false;
            download.Text = Strings.Get("Private.Cancel");
            result.Text = Strings.Get("Private.Verifying");
            DirectoryInfo? staging = null;
            string? path = null;
            bool launched = false;
            try
            {
                staging = Directory.CreateTempSubdirectory("HASS.Agent-");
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
                Close();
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
                    betas.Enabled = check.Enabled = true;
                    download.Text = Strings.Get("About.UpdateDownload");
                }
            }
        }
    }

    private async void Connect(Func<(bool Hold, bool Music, int Minutes, PrivateRules Rules)> settings)
    {
        if (_stop is not null)
        {
            _stop.Cancel();
            return;
        }
        using var stop = new CancellationTokenSource();
        _stop = stop;
        var hasSaved = _forget.Enabled;
        _saveUrl.Enabled = _server.Enabled = _code.Enabled = _remember.Enabled = _forget.Enabled = false;
        _connect.Text = Strings.Get("Private.Stop");
        _status.Text = Strings.Get("Private.Wait");
        try
        {
            using var client = new PrivateClient();
            var server = _server.Text.Trim();
            var code = _code.Text.Trim();
            _code.Clear();
            var credential = _remember.Checked && code.Length == 0
                ? _profile.TokenFor(server) ?? string.Empty : string.Empty;
            var storageFailed = false;
            void Save(string secret)
            {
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
        catch (Exception)
        {
            if (!IsDisposed && !Disposing)
            {
                _status.Text = Strings.Get(stop.IsCancellationRequested ? "Private.Hint" : "Private.Error");
            }
        }
        finally
        {
            _stop = null;
            if (!IsDisposed)
            {
                _saveUrl.Enabled = _server.Enabled = _code.Enabled = _remember.Enabled = true;
                _forget.Enabled = hasSaved;
                UpdateCodeHint();
                _connect.Text = Strings.Get("Private.Connect");
            }
        }
    }
}
