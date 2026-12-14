using HASS.Agent.Companion.Localization;

namespace HASS.Agent.Companion.PrivateAccess;

internal sealed class PrivateRulesForm : Form
{
    internal PrivateRules Result { get; private set; }

    internal PrivateRulesForm(PrivateRules current)
    {
        Result = current;
        Text = Strings.Get("Private.Rules");
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        var panel = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Padding = new Padding(14) };
        Controls.Add(panel);
        var window = new CheckBox { Text = Strings.Get("Private.SendWindow"), Checked = current.SendWindow, AutoSize = true };
        var media = new CheckBox { Text = Strings.Get("Private.SendMedia"), Checked = current.SendMedia, AutoSize = true };
        panel.Controls.Add(window);
        panel.Controls.Add(media);
        panel.Controls.Add(new Label { Text = Strings.Get("Private.RuleHint"), AutoSize = true, MaximumSize = new Size(490, 0) });
        var rows = new List<(ComboBox Kind, TextBox Pattern)>();
        foreach (var rule in current.Slots)
        {
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            row.Controls.Add(new Label { Text = (rows.Count + 1).ToString(), AutoSize = true, Anchor = AnchorStyles.Left });
            var kind = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 245 };
            foreach (var item in Enum.GetValues<RuleKind>()) kind.Items.Add(Strings.Get("Private.Rule" + item));
            var pattern = new TextBox { Width = 195, MaxLength = 128, Text = rule.Text };
            kind.SelectedIndexChanged += (_, _) => pattern.Enabled = (RuleKind)kind.SelectedIndex is not (RuleKind.Off or RuleKind.Playing);
            kind.SelectedIndex = (int)rule.Kind;
            rows.Add((kind, pattern));
            row.Controls.AddRange([kind, pattern]);
            panel.Controls.Add(row);
        }
        var save = new Button { Text = Strings.Get("Private.SaveRules"), AutoSize = true };
        save.Click += (_, _) =>
        {
            var slots = new List<LocalRule>();
            foreach (var (kind, pattern) in rows)
            {
                if (pattern.Enabled && string.IsNullOrWhiteSpace(pattern.Text))
                {
                    MessageBox.Show(this, Strings.Get("Private.RuleMissing"), Text);
                    pattern.Focus();
                    return;
                }
                slots.Add(new LocalRule((RuleKind)kind.SelectedIndex, pattern.Enabled ? pattern.Text.Trim() : ""));
            }
            Result = new PrivateRules(window.Checked, media.Checked, slots.ToArray());
            DialogResult = DialogResult.OK;
        };
        var cancel = new Button { Text = Strings.Get("Private.Cancel"), AutoSize = true, DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { AutoSize = true };
        buttons.Controls.AddRange([save, cancel]);
        panel.Controls.Add(buttons);
        AcceptButton = save;
        CancelButton = cancel;
    }
}
