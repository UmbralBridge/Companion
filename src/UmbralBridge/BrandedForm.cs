using Microsoft.Win32;

namespace UmbralBridge.Companion;

/// <summary>Windows sends preference changes even to the hidden companion window.</summary>
internal class BrandedForm : Form
{
    private const string Personalize = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private NotifyIcon? _tray;
    private Icon? _windowIcon;
    private Icon? _trayIcon;
    private (bool Apps, bool System, int Size)? _current;

    internal static bool IsDark(object? preference, bool fallback = false) =>
        preference is int value ? value == 0 : fallback;

    protected static bool ReadDark(string key, bool fallback = false)
    {
        try { return IsDark(Registry.GetValue(Personalize, key, null), fallback); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return fallback;
        }
    }

    internal static Icon LoadIcon(bool dark, int size)
    {
        var resource = dark ? "umbralbridge-dark.ico" : "umbralbridge.ico";
        using var stream = typeof(BrandedForm).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException(resource);
        return new Icon(stream, size, size);
    }

    protected void AttachTray(NotifyIcon tray)
    {
        _tray = tray;
        if (tray.ContextMenuStrip is { } menu)
        {
            menu.Opening += (_, _) =>
            {
                if (SystemInformation.HighContrast) { menu.RenderMode = ToolStripRenderMode.System; menu.ResetForeColor(); menu.ResetBackColor(); return; }
                var p = ReadDark("SystemUsesLightTheme", ReadDark("AppsUseLightTheme"))
                    ? PrivateAccess.CompanionTheme.Dark : PrivateAccess.CompanionTheme.Light;
                menu.ForeColor = p.Ink;
                menu.BackColor = p.Rail;
                menu.Renderer = new ToolStripProfessionalRenderer(new TrayPalette(p)) { RoundedEdges = false };
            };
        }
        UpdateBrand();
    }

    private sealed class TrayPalette(PrivateAccess.CompanionTheme p) : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => p.Rail;
        public override Color ImageMarginGradientBegin => p.Rail;
        public override Color ImageMarginGradientMiddle => p.Rail;
        public override Color ImageMarginGradientEnd => p.Rail;
        public override Color MenuBorder => p.Line;
        public override Color MenuItemBorder => p.Selection;
        public override Color MenuItemSelected => p.Selection;
        public override Color MenuItemSelectedGradientBegin => p.Selection;
        public override Color MenuItemSelectedGradientEnd => p.Selection;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdateBrand();
    }

    protected override void WndProc(ref Message m)
    {
        const int settingChange = 0x001A, themeChanged = 0x031A, dpiChanged = 0x02E0;
        base.WndProc(ref m);
        if (m.Msg is settingChange or themeChanged or dpiChanged && IsHandleCreated && !Disposing)
            UpdateBrand();
    }

    protected virtual void ApplyTheme(bool dark) => PrivateAccess.SettingsShell.PaintTheme(this, dark);

    private void UpdateBrand()
    {
        bool apps = ReadDark("AppsUseLightTheme");
        bool system = ReadDark("SystemUsesLightTheme", apps);
        int size = LogicalToDeviceUnits(16);
        if (_current == (apps, system, size) && (_tray is null || _trayIcon is not null)) return;
        _current = (apps, system, size);
        ApplyTheme(apps);

        var previous = _windowIcon;
        Icon = _windowIcon = LoadIcon(apps, size * 2);
        previous?.Dispose();
        if (_tray is null) return;
        previous = _trayIcon;
        _tray.Icon = _trayIcon = LoadIcon(system, size);
        previous?.Dispose();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        _windowIcon?.Dispose();
        _trayIcon?.Dispose();
    }
}
