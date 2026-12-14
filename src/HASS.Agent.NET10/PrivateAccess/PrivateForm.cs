using System.Diagnostics;
using HASS.Agent.Companion.Configuration;
using HASS.Agent.Companion.Localization;
using HASS.Agent.Companion.Runtime;

namespace HASS.Agent.Companion.PrivateAccess;

internal sealed class PrivateForm : Form
{
    private readonly TextBox _server = new() { Text = "https://", Dock = DockStyle.Top };
    private readonly TextBox _token = new() { UseSystemPasswordChar = true, Dock = DockStyle.Top };
    private readonly TextBox _code = new() { UseSystemPasswordChar = true, Dock = DockStyle.Top };
    private readonly Button _connect = new() { Text = Strings.Get("Private.Connect"), AutoSize = true };
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(430, 0), Text = Strings.Get("Private.Hint") };
    private CancellationTokenSource? _stop;

    private const string LanguageKey = @"HKEY_CURRENT_USER\Software\HASS.Agent.NET10\Private";
    internal static string PreferredLanguage =>
        Microsoft.Win32.Registry.GetValue(LanguageKey, "Language", null) as string ?? Strings.SystemLanguage;

    public PrivateForm()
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
        foreach (var (name, field) in new[] { ("Server", _server), ("Token", _token), ("Code", _code) })
        {
            fields.Controls.Add(new Label { Text = Strings.Get("Private." + name), AutoSize = true });
            fields.Controls.Add(field);
        }
        var hold = new CheckBox { Text = Strings.Get("Private.Hold"), AutoSize = true };
        var music = new CheckBox { Text = Strings.Get("Private.Music"), AutoSize = true, Checked = true };
        var minutes = new NumericUpDown { Minimum = 1, Maximum = 240, Value = 5 };
        fields.Controls.Add(new Label { Text = Strings.Get("Private.Idle"), AutoSize = true });
        fields.Controls.Add(minutes);
        fields.Controls.Add(music);
        fields.Controls.Add(hold);
        fields.Controls.Add(_connect);
        fields.Controls.Add(_status);
        AddUpdateCheck(fields);
        Controls.Add(fields);
        _connect.Click += (_, _) => Connect(() => (hold.Checked, music.Checked, (int)minutes.Value));
        FormClosing += (_, _) => _stop?.Cancel();
    }

    private void AddUpdateCheck(TableLayoutPanel fields)
    {
        var check = new Button { AutoSize = true, Text = Strings.Get("About.CheckUpdates") };
        var result = new LinkLabel { AutoSize = true, MaximumSize = new Size(430, 0) };
        var timer = new System.Windows.Forms.Timer { Interval = (int)TimeSpan.FromHours(12).TotalMilliseconds };
        fields.Controls.Add(check);
        fields.Controls.Add(result);
        result.LinkClicked += (_, _) => Process.Start(new ProcessStartInfo(AppUpdateService.ReleasesPage) { UseShellExecute = true });
        check.Click += Check;
        Shown += Check;
        timer.Tick += Check;
        timer.Start();
        Disposed += (_, _) => timer.Dispose();

        async void Check(object? sender, EventArgs args)
        {
            if (!check.Enabled) return;
            check.Enabled = false;
            result.Text = Strings.Get("About.CheckingUpdates");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var update = await AppUpdateService.CheckAsync(CompanionSettings.GetSoftwareVersion(), cancellationToken: timeout.Token);
            if (IsDisposed || Disposing) return;
            check.Enabled = true;
            result.Text = update.Error is not null ? Strings.Get("About.UpdateCheckFailed")
                : update.ReleaseUrl == AppUpdateService.ReleasesPage ? Strings.Get("About.NoReleasesYet")
                : string.Format(Strings.Get(update.UpdateAvailable ? "About.UpdateHeading" : "About.NoUpdates"), update.LatestVersion);
        }
    }

    private async void Connect(Func<(bool Hold, bool Music, int Minutes)> settings)
    {
        if (_stop is not null)
        {
            _stop.Cancel();
            return;
        }
        using var stop = new CancellationTokenSource();
        _stop = stop;
        _server.Enabled = _token.Enabled = _code.Enabled = false;
        _connect.Text = Strings.Get("Private.Stop");
        _status.Text = Strings.Get("Private.Wait");
        try
        {
            using var client = new PrivateClient();
            var connection = client.RunAsync(_server.Text.Trim(), _token.Text.Trim(), _code.Text.Trim(),
                online => _status.Text = Strings.Get(online ? "Private.Sharing" : "Private.Wait"), settings, stop.Token);
            _token.Clear();
            _code.Clear();
            await connection;
        }
        catch (Exception)
        {
            if (!IsDisposed)
            {
                _status.Text = Strings.Get(stop.IsCancellationRequested ? "Private.Hint" : "Private.Error");
            }
        }
        finally
        {
            _stop = null;
            if (!IsDisposed)
            {
                _server.Enabled = _token.Enabled = _code.Enabled = true;
                _connect.Text = Strings.Get("Private.Connect");
            }
        }
    }
}
