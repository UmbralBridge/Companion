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

    private static bool ReadDark(string key, bool fallback = false)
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
        UpdateBrand();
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

    private void UpdateBrand()
    {
        bool apps = ReadDark("AppsUseLightTheme");
        bool system = ReadDark("SystemUsesLightTheme", apps);
        int size = LogicalToDeviceUnits(16);
        if (_current == (apps, system, size) && (_tray is null || _trayIcon is not null)) return;
        _current = (apps, system, size);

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
