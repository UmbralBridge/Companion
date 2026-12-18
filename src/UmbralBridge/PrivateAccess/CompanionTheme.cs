using System.Drawing.Drawing2D;

namespace UmbralBridge.Companion.PrivateAccess;

// The two palettes follow branding/dark.svg and branding/light.svg.
internal sealed record CompanionTheme(Color Canvas, Color Rail, Color Surface, Color Ink, Color Muted,
    Color Accent, Color AccentEnd, Color OnAccent, Color Selection, Color Hover, Color Line, Color Danger)
{
    internal static readonly CompanionTheme Dark = new(
        C(0x191817), C(0x22201F), C(0x302D2B), C(0xFAF5EF), C(0xC8BBB0),
        C(0xF1A66E), C(0xDC8B50), C(0x25150C), C(0x543321), C(0x42332B), C(0x514942), C(0xFF9886));
    internal static readonly CompanionTheme Light = new(
        C(0xFFFEFC), C(0xF7F3EF), C(0xFFFFFF), C(0x30251F), C(0x705E53),
        C(0x823819), C(0x9A4D2A), C(0xFFFFFF), C(0xF9E2D1), C(0xF2E6DD), C(0xDCD2C9), C(0xA52E20));
    private static Color C(int rgb) => Color.FromArgb(255,Color.FromArgb(rgb));
}

internal sealed class ShellButton : Button
{
    private bool _hover;
    internal string? Glyph;
    internal CompanionTheme Palette = CompanionTheme.Light;
    public ShellButton()
    {
        DoubleBuffered = true;
        MinimumSize = new Size(0, LogicalToDeviceUnits(34));
    }
    public override Size GetPreferredSize(Size proposedSize)
    {
        var size = base.GetPreferredSize(proposedSize);
        if (AutoSize && Text != null) size.Width = Math.Max(size.Width, TextRenderer.MeasureText(Text, Font).Width + LogicalToDeviceUnits(28));
        return size;
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (SystemInformation.HighContrast || Width < 18 || Height < 18) { base.OnPaint(e); return; }
        var p = Palette;
        var g = e.Graphics;
        var rect = new Rectangle(1, 1, Width - 3, Height - 3);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = new GraphicsPath();
        int d = Math.Min(LogicalToDeviceUnits(16), Math.Min(rect.Width, rect.Height));
        path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
        path.AddArc(rect.Right-d, rect.Top, d, d, 270, 90);
        path.AddArc(rect.Right-d, rect.Bottom-d, d, d, 0, 90);
        path.AddArc(rect.Left, rect.Bottom-d, d, d, 90, 90);
        path.CloseFigure();
        var primary = Enabled && Tag is "primary";
        var bg = Tag switch {
            "active" or "enabled" => p.Selection,
            _ when _hover && Enabled => p.Hover,
            "link" => Parent?.BackColor ?? p.Canvas,
            _ => p.Surface
        };
        using var fill = new LinearGradientBrush(rect, primary ? (_hover ? p.AccentEnd : p.Accent) : bg,
            primary ? (_hover ? p.Accent : p.AccentEnd) : bg, LinearGradientMode.Horizontal);
        g.FillPath(fill, path);
        if (!primary && Tag is not ("active" or "enabled" or "link"))
        {
            using var pen = new Pen(p.Line);
            g.DrawPath(pen,path);
        }
        if (Tag is "active")
        {
            using var marker = new Pen(p.Accent, LogicalToDeviceUnits(3));
            g.DrawLine(marker, 3, Height/4, 3, Height*3/4);
        }
        var ink = !Enabled ? p.Muted : primary ? p.OnAccent : Tag switch {
            "remove" => p.Danger, "active" or "enabled" => p.Accent, _ => p.Ink
        };
        var flags = TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter |
            (TextAlign == ContentAlignment.MiddleLeft ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter);
        if (UseMnemonic == false) flags |= TextFormatFlags.NoPrefix;
        rect.Inflate(-Math.Max(4,Padding.Left),0);
        if (Glyph != null)
        {
            ShellGlyph.Draw(g,Glyph,LogicalToDeviceUnits(23),Height/2,LogicalToDeviceUnits(17),Enabled ? p.Accent : p.Muted);
            int inset = LogicalToDeviceUnits(32);
            rect.X += inset;
            rect.Width = Math.Max(1,rect.Width-inset);
        }
        TextRenderer.DrawText(g,Text,Font,rect,ink,flags);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,rect,ink,bg);
    }
}
