using System.Drawing.Drawing2D;

namespace UmbralBridge.Companion.PrivateAccess;

// Keep the native edit control for password masking, selection, IME and accessibility.
internal sealed class ShellField : Panel
{
    private readonly TextBox _input;
    private readonly bool _search;
    internal CompanionTheme Palette = CompanionTheme.Light;

    internal ShellField(TextBox input, bool search = false)
    {
        DoubleBuffered = true;
        _input = input;
        _search = search;
        Anchor = input.Anchor;
        Dock = input.Dock;
        Width = input.Width;
        input.Dock = DockStyle.None;
        input.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        input.Enter += (_, _) => Invalidate();
        input.Leave += (_, _) => Invalidate();
        Controls.Add(input);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_input == null) return;
        int pad = LogicalToDeviceUnits(10);
        int left = _search ? LogicalToDeviceUnits(34) : pad;
        Height = _input.PreferredHeight + LogicalToDeviceUnits(16);
        _input.SetBounds(left, (Height - _input.PreferredHeight)/2, Math.Max(1, Width-left-pad), _input.PreferredHeight);
    }

    protected override void OnClick(EventArgs e) { base.OnClick(e); _input.Focus(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (SystemInformation.HighContrast || Width < 20) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var color = ContainsFocus ? Palette.Accent : Palette.Line;
        using var pen = new Pen(color, LogicalToDeviceUnits(ContainsFocus ? 2 : 1));
        using var fill = new SolidBrush(Palette.Surface);
        int r = LogicalToDeviceUnits(7);
        var rect = new Rectangle(1,1,Width-3,Height-3);
        g.FillRoundedRectangle(fill, rect, new Size(r,r));
        g.DrawRoundedRectangle(pen, rect, new Size(r,r));
        if (_search) ShellGlyph.Draw(g, "\uE721", LogicalToDeviceUnits(17), Height/2, LogicalToDeviceUnits(15), Palette.Muted);
    }
}

internal sealed class ShellCheck : CheckBox
{
    internal CompanionTheme Palette = CompanionTheme.Light;
    public ShellCheck()
    {
        DoubleBuffered = true;
        Padding = new Padding(LogicalToDeviceUnits(18),LogicalToDeviceUnits(4),0,LogicalToDeviceUnits(4));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (SystemInformation.HighContrast) { base.OnPaint(e); return; }
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Palette.Canvas);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int s = LogicalToDeviceUnits(17), r = LogicalToDeviceUnits(4);
        var box = new Rectangle(1,(Height-s)/2,s,s);
        var ink = Enabled ? Palette.Ink : Palette.Muted;
        var accent = Enabled ? Palette.Accent : Palette.Muted;
        using var fill = new SolidBrush(Checked ? accent : Palette.Surface);
        using var pen = new Pen(Checked || Focused ? accent : Palette.Muted, 1.3f);
        g.FillRoundedRectangle(fill,box,new Size(r,r));
        g.DrawRoundedRectangle(pen,box,new Size(r,r));
        if (Checked) ShellGlyph.Draw(g,"\uE73E",box.Left+s/2,Height/2,s-3,Palette.OnAccent);
        int x = LogicalToDeviceUnits(26);
        var rect = new Rectangle(x,0,Math.Max(1,Width-x),Height);
        TextRenderer.DrawText(g,Text,Font,rect,ink,TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.VerticalCenter);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,rect,ink,BackColor);
    }
}

// Retain native ComboBox navigation, popup and accessibility for single-choice fields.
internal sealed class ShellCombo : ComboBox
{
    internal CompanionTheme Palette = CompanionTheme.Light;

    public ShellCombo()
    {
        if (SystemInformation.HighContrast) return;
        DrawMode = DrawMode.OwnerDrawFixed;
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        ItemHeight = Font.Height + LogicalToDeviceUnits(9);
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        if (DrawMode == DrawMode.OwnerDrawFixed) ItemHeight = Font.Height + LogicalToDeviceUnits(9);
    }

    protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var selected = e.State.HasFlag(DrawItemState.Selected);
        using var fill = new SolidBrush(selected ? Palette.Selection : Palette.Surface);
        e.Graphics.FillRectangle(fill,e.Bounds);
        var rect = Rectangle.Inflate(e.Bounds,-4,0);
        TextRenderer.DrawText(e.Graphics,GetItemText(Items[e.Index]),Font,rect,Palette.Ink,
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        e.DrawFocusRectangle();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 30 || Height < 10) return;
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Palette.Canvas);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(1,1,Width-3,Height-3);
        int r = LogicalToDeviceUnits(7);
        using var fill = new SolidBrush(Palette.Surface);
        using var stroke = new Pen(Focused ? Palette.Accent : Palette.Line, Focused ? 2 : 1);
        g.FillRoundedRectangle(fill,rect,new Size(r,r));
        g.DrawRoundedRectangle(stroke,rect,new Size(r,r));
        int pad = LogicalToDeviceUnits(9);
        ShellGlyph.Draw(g,"\uE70D",Width-2*pad,Height/2,LogicalToDeviceUnits(12),Palette.Accent);
        TextRenderer.DrawText(g,Text,Font,new Rectangle(pad,0,Math.Max(1,Width-4*pad),Height),
            Enabled ? Palette.Ink : Palette.Muted,TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }
}

internal static class ShellGlyph
{
    internal static void Draw(Graphics g, string glyph, int x, int y, int size, Color color)
    {
        if (glyph == "folder")
        {
            using var pen = new Pen(color, Math.Max(1f, size / 15f)) { LineJoin = LineJoin.Round };
            float left = x - size / 2f, top = y - size * .35f;
            PointF P(float u, float v) => new(left + u * size, top + v * size);
            g.DrawPolygon(pen, new PointF[] { P(0,0), P(.36f,0), P(.5f,.15f), P(1,.15f), P(1,.72f), P(0,.72f) });
            g.DrawLine(pen,P(0,.28f),P(1,.28f));
            return;
        }
        using var font = new Font("Segoe MDL2 Assets",size,FontStyle.Regular,GraphicsUnit.Pixel);
        var rect = new Rectangle(x-size,y-size,size*2,size*2);
        TextRenderer.DrawText(g,glyph,font,rect,color,TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}
