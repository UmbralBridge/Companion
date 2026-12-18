using UmbralBridge.Companion.Localization;

namespace UmbralBridge.Companion.PrivateAccess;

internal sealed class PrivateRulesForm : BrandedForm
{
    internal PrivateRules Result { get; private set; }

    internal PrivateRulesForm(PrivateRules current)
    {
        Result = current;
        Text = Strings.Get("Private.Rules");
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = false;
        Font = new Font("Segoe UI", 10f);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        var panel = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Padding = new Padding(14) };
        Controls.Add(panel);
        var window = new ShellCheck { Text = Strings.Get("Private.SendWindow"), Checked = current.SendWindow, AutoSize = true };
        var media = new ShellCheck { Text = Strings.Get("Private.SendMedia"), Checked = current.SendMedia, AutoSize = true };
        panel.Controls.Add(window);
        panel.Controls.Add(media);
        int Dp(int value) => (int)Math.Round(value * DeviceDpi / 96f);
        panel.Controls.Add(new Label { Text = Strings.Get("Private.RuleHint"), AutoSize = true, MaximumSize = new Size(Dp(590), 0) });
        var grid = new TableLayoutPanel { AutoSize = true, ColumnCount = 5, Margin = new Padding(0, Dp(10), 0, Dp(6)) };
        panel.Controls.Add(grid);
        foreach (var title in new[] { "#", "Private.RuleName", "Private.RuleCondition", "Private.RulePattern" })
            grid.Controls.Add(new Label { Text = title == "#" ? title : Strings.Get(title), AutoSize = true });
        grid.Controls.Add(new Label { AutoSize = true });
        var help = new Label { Tag = "caption", AutoSize = true, MaximumSize = new Size(Dp(590), 0), MinimumSize = new Size(0, Dp(44)) };
        panel.Controls.Add(help);
        void Explain(int number, RuleKind condition) =>
            help.Text = $"#{number} · " + Strings.Get("Private.Help" + condition);
        var rows = new List<(ComboBox Kind, TextBox Pattern, TextBox Name)>();
        foreach (var rule in current.Slots)
        {
            var name = new TextBox { Width = Dp(170), MaxLength = 64, Text = rule.Name, AccessibleName = Strings.Get("Private.RuleName") };
            grid.Controls.Add(new Label { Text = (rows.Count + 1).ToString(), AutoSize = true, Anchor = AnchorStyles.Left });
            var kind = new ShellCombo { Anchor = AnchorStyles.Left, DropDownStyle = ComboBoxStyle.DropDownList, Width = Dp(208), AccessibleName = Strings.Get("Private.RuleCondition") };
            foreach (var item in Enum.GetValues<RuleKind>()) kind.Items.Add(Strings.Get("Private.Rule" + item));
            var pattern = new TextBox { Width = Dp(165), AccessibleName = Strings.Get("Private.RulePattern"), MaxLength = 128, Text = rule.Text };
            int number = rows.Count + 1;
            var browse = new ShellButton { Text = "…", Width = Dp(32), Height = pattern.Height,
                AccessibleName = Strings.Get("Private.BrowseApp") };
            browse.Click += (_, _) =>
            {
                using var dialog = new OpenFileDialog { Title = Strings.Get("Private.BrowseApp"),
                    Filter = "*.exe|*.exe", RestoreDirectory = true, AddToRecent = false };
                if (dialog.ShowDialog(this) == DialogResult.OK) pattern.Text = dialog.SafeFileName;
            };
            kind.SelectedIndexChanged += (_, _) =>
            {
                var condition = (RuleKind)kind.SelectedIndex;
                bool app = condition is RuleKind.Foreground or RuleKind.Running;
                browse.Enabled = app;
                pattern.Enabled = app || condition is RuleKind.Window or RuleKind.Media;
                pattern.PlaceholderText = app ? "vlc.exe" : condition switch
                {
                    RuleKind.Window => "Firefox",
                    RuleKind.Media => "S02E01",
                    _ => ""
                };
                Explain(number, condition);
            };
            foreach (Control control in new Control[] { name, kind, pattern, browse })
                control.Enter += (_, _) => Explain(number, (RuleKind)kind.SelectedIndex);
            kind.SelectedIndex = (int)rule.Kind;
            rows.Add((kind, pattern, name));
            grid.Controls.AddRange([new ShellField(name), kind, new ShellField(pattern), browse]);
        }
        Explain(1, current.Slots[0].Kind);
        var save = new ShellButton { Tag = "primary", Text = Strings.Get("Private.SaveRules"), AutoSize = true };
        save.Click += (_, _) =>
        {
            var slots = new List<LocalRule>();
            foreach (var (kind, pattern, name) in rows)
            {
                if (pattern.Enabled && string.IsNullOrWhiteSpace(pattern.Text))
                {
                    MessageBox.Show(this, Strings.Get("Private.RuleMissing"), Text);
                    pattern.Focus();
                    return;
                }
                var label = new string(name.Text.Where(c => !char.IsControl(c)).ToArray()).Trim();
                slots.Add(new LocalRule((RuleKind)kind.SelectedIndex, pattern.Enabled ? pattern.Text.Trim() : "", label));
            }
            Result = new PrivateRules(window.Checked, media.Checked, slots.ToArray());
            DialogResult = DialogResult.OK;
        };
        var cancel = new ShellButton { Text = Strings.Get("Private.Cancel"), AutoSize = true, DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { AutoSize = true };
        buttons.Controls.AddRange([save, cancel]);
        panel.Controls.Add(buttons);
        AcceptButton = save;
        CancelButton = cancel;
    }
}
