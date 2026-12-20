using System.Runtime.InteropServices;


namespace UmbralBridge.Companion.SystemStatus;

internal sealed class MonitorPowerStateService : IDisposable
{
    private const uint DeviceNotifyWindowHandle = 0x0;
    private const int WmPowerBroadcast = 0x0218;
    private const int PbtPowerSettingChange = 0x8013;
    private static readonly Guid ConsoleDisplayState = new("6fe69556-704a-47a0-8f24-c28d936fda47");

    private delegate nint Subclass(nint hwnd, uint msg, nuint w, nint l, nuint id, nuint data);
    private readonly Subclass callback;
    private nint window;
    private IntPtr _registrationHandle;

    public MonitorPowerStateService()
    {
        callback = WndProc;
        window = CreateWindowEx(0, "STATIC", null, 0, 0, 0, 0, 0, new nint(-3), 0, 0, 0);
        if (window == 0 || !SetWindowSubclass(window, callback, 1, 0)) { Dispose(); return; }
        _registrationHandle = RegisterPowerSettingNotification(window, ConsoleDisplayState, DeviceNotifyWindowHandle);
    }

    /// <summary>Raised when the monitor power state actually changes (on/off/dimmed) — drives push updates.</summary>
    public event EventHandler? StateChanged;

    public string State { get; private set; } = "unknown";

    public void Dispose()
    {
        if (_registrationHandle != IntPtr.Zero)
        {
            _ = UnregisterPowerSettingNotification(_registrationHandle);
            _registrationHandle = IntPtr.Zero;
        }

        if (window == 0) return;
        RemoveWindowSubclass(window, callback, 1);
        DestroyWindow(window);
        window = 0;
    }

    private nint WndProc(nint hwnd, uint msg, nuint w, nint l, nuint id, nuint data)
    {
        if (msg == WmPowerBroadcast && w == PbtPowerSettingChange && l != 0)
        {
            var settings = Marshal.PtrToStructure<PowerBroadcastSetting>(l);
            if (settings.PowerSetting == ConsoleDisplayState && settings.DataLength == sizeof(uint))
            {
                var newState = settings.Data switch
                {
                    0 => "off",
                    1 => "on",
                    2 => "dimmed",
                    _ => "unknown"
                };

                if (newState != State)
                {
                    State = newState;
                    StateChanged?.Invoke(this, EventArgs.Empty);
                }

                return 1;
            }
        }
        return DefSubclassProc(hwnd, msg, w, l);
    }

    [DllImport("user32", CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowEx(uint ex, string cls, string? title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32")] private static extern bool DestroyWindow(nint hwnd);
    [DllImport("comctl32")] private static extern bool SetWindowSubclass(nint hwnd, Subclass proc, nuint id, nuint data);
    [DllImport("comctl32")] private static extern bool RemoveWindowSubclass(nint hwnd, Subclass proc, nuint id);
    [DllImport("comctl32")] private static extern nint DefSubclassProc(nint hwnd, uint msg, nuint w, nint l);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr RegisterPowerSettingNotification(IntPtr handle, [In] Guid powerSettingGuid, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterPowerSettingNotification(IntPtr handle);

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct PowerBroadcastSetting
    {
        public Guid PowerSetting;
        public uint DataLength;
        public uint Data;
    }
}
