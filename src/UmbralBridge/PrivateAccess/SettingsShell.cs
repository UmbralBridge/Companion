using UmbralBridge.Companion.Localization;
using System.Runtime.InteropServices;

namespace UmbralBridge.Companion.PrivateAccess;

internal sealed partial class SettingsShell
{
    private readonly Dictionary<string, Panel> _pages = [];
    private readonly Dictionary<string, Button> _links = [];
    private readonly Func<int,int> _dp;
    private readonly Panel _menu;
    internal Panel Navigation { get; }
    internal Panel Content { get; } = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };

    internal SettingsShell(Func<int,int> dp)
    {
        _dp = dp;
        Navigation = new Panel { Dock = DockStyle.Left, Width = dp(263), Padding = new Padding(dp(12)), Tag = "rail", Font = new Font("Segoe UI", 10f) };
        _menu = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        Navigation.Controls.Add(_menu);
        var brand = new Panel { Dock = DockStyle.Top, Height = dp(72), AccessibleName = "UmbralBridge" };
        brand.Paint += (_, e) =>
        {
            var p = _dark ? CompanionTheme.Dark : CompanionTheme.Light;
            int size = brand.LogicalToDeviceUnits(38);
            using var icon = BrandedForm.LoadIcon(_dark, size);
            var g = e.Graphics;
            g.DrawIcon(icon, new Rectangle(4, (brand.Height-size)/2, size, size));
            using var font = new Font("Segoe UI", 15, FontStyle.Bold);
            using var first = new SolidBrush(SystemInformation.HighContrast ? SystemColors.WindowText : p.Accent);
            using var last = new SolidBrush(SystemInformation.HighContrast ? SystemColors.WindowText : p.AccentEnd);
            float x = size + 12, y = (brand.Height-font.GetHeight(g))/2;
            g.DrawString("Umbral", font, first, x, y, StringFormat.GenericTypographic);
            x += g.MeasureString("Umbral",font,1000,StringFormat.GenericTypographic).Width;
            g.DrawString("Bridge", font, last, x, y, StringFormat.GenericTypographic);
        };
        Navigation.Controls.Add(brand);
    }

    private Button Link(string text, string icon, Panel parent, Action click)
    {
        var row = new ShellButton { Font = new Font("Segoe UI", 10.5f), Text = text, Glyph = icon, AccessibleName = text, Dock = DockStyle.Top,
            TextAlign = ContentAlignment.MiddleLeft, Height = _dp(46), Padding = new Padding(_dp(7),0,0,0),
            Tag = "link", UseMnemonic = false, AutoEllipsis = true };
        row.Click += (_, _) => click();
        parent.Controls.Add(row);
        row.BringToFront();
        return row;
    }

    internal void AddPage(string key, Panel page)
    {
        Content.Controls.Add(page);
        page.Visible = false;
        _pages.Add(key, page);
        var update = key == "UpdatesTab";
        var label = Strings.Get("Private." + key);
        var row = Link(label, key switch { "ConnectionTab" => "\uE701", "PreferencesTab" => "\uE713", _ => "\uE896" },
            update ? Navigation : _menu, () => SelectPage(key));
        if (update) { row.Dock = DockStyle.Bottom; row.SendToBack(); }
        _links.Add(key, row);
    }

    internal void SelectPage(string key)
    {
        foreach (var (name, panel) in _pages) panel.Visible = name == key;
        foreach (var (name, button) in _links)
        {
            button.Tag = name == key ? "active" : "link";
            Style(button, _dark);
        }
    }

    private static bool _dark;
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    internal static void PaintTheme(Control root, bool dark)
    {
        _dark = dark;
        if (root is Form form && form.IsHandleCreated)
        {
            int useDark = dark ? 1 : 0;
            DwmSetWindowAttribute(form.Handle, 20, ref useDark, 4);
        }
        Style(root, dark);
        root.ControlAdded -= Added;
        root.ControlAdded += Added;
        foreach (Control c in root.Controls) PaintTheme(c, dark);
    }

    private static void Added(object? sender, ControlEventArgs e)
    {
        if (e.Control != null) PaintTheme(e.Control, _dark);
    }

    private static void Style(Control c, bool dark)
    {
        if (SystemInformation.HighContrast) return;
        var p = dark ? CompanionTheme.Dark : CompanionTheme.Light;
        c.ForeColor = c.Tag is "caption" ? p.Muted : p.Ink;
        if (c is Form) c.BackColor = p.Canvas;
        else if (c.Tag is "surface") c.BackColor = dark ? Color.FromArgb(37,35,33) : Color.FromArgb(248,245,242);
        else if (c.Tag is "rail") c.BackColor = p.Rail;
        else if (c is ShellField field) { field.Palette = p; field.Invalidate(); }
        else if (c is ShellCheck check) { check.Palette = p; check.Invalidate(); }
        else if (c is TextBoxBase or ComboBox or NumericUpDown)
        {
            c.BackColor = p.Surface;
            if (c is ShellCombo combo) { combo.Palette = p; combo.Invalidate(); }
            if (c is NumericUpDown number) number.BorderStyle = BorderStyle.FixedSingle;
            if (c is TextBoxBase box) box.BorderStyle = c.Parent is ShellField ? BorderStyle.None : BorderStyle.FixedSingle;
        }
        else if (c is ShellButton b)
        {
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = Color.Transparent;
            b.Palette = p;
            b.Invalidate();
        }
        else if (c is LinkLabel link) link.LinkColor = p.Accent;
    }
}
