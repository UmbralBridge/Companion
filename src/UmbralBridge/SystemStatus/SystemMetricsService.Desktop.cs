using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace UmbralBridge.Companion.SystemStatus;

internal sealed partial class SystemMetricsService
{
    internal static (string Title, string ProcessName) ReadActiveWindow()
    {
        var handle = GetForegroundWindow();
        if (handle == IntPtr.Zero)
        {
            return (string.Empty, string.Empty);
        }

        var titleBuilder = new StringBuilder(512);
        _ = GetWindowText(handle, titleBuilder, titleBuilder.Capacity);

        var processName = string.Empty;
        _ = GetWindowThreadProcessId(handle, out var processId);
        if (processId > 0)
        {
            try
            {
                using var process = Process.GetProcessById((int)processId);
                processName = process.ProcessName;
            }
            catch
            {
                processName = string.Empty;
            }
        }

        return (titleBuilder.ToString(), processName);
    }

    internal static long IdleSeconds(long now, uint last) => unchecked((uint)now - last) / 1000L;

    internal static long? ReadIdleTimeSeconds()
    {
        var input = new LastInputInfo
        {
            Size = (uint)Marshal.SizeOf<LastInputInfo>()
        };

        if (!GetLastInputInfo(ref input))
        {
            return null;
        }

        return IdleSeconds(Environment.TickCount64, input.Time);
    }

    // Whether this session is locked, as Windows keeps it for the session itself
    // (WTSSessionInfoEx). The input desktop was read before: Windows 11 shows the lock
    // screen on the user's own desktop, so it read as locked only for a moment while the
    // lock screen came up and the sensor fell back to unlocked within seconds.
    private static bool? ReadSessionLocked() => ReadSessionLocked(false);

    internal static bool? ReadSessionLocked(bool strict)
    {
        using var current = Process.GetCurrentProcess();
        var sessionId = (uint)current.SessionId;
        if (!WTSQuerySessionInformation(IntPtr.Zero, sessionId, WtsInfoClass.SessionInfoEx, out var buffer, out var bytesReturned))
        {
            return strict ? null : IsLogonUiRunning(sessionId);
        }

        try
        {
            if (bytesReturned < WtsInfoExFlagsOffset + sizeof(int) || Marshal.ReadInt32(buffer) != 1)
            {
                return strict ? null : IsLogonUiRunning(sessionId);
            }

            if (strict)
            {
                // SessionState immediately precedes SessionFlags. Only WTSActive can share.
                return Marshal.ReadInt32(buffer, WtsInfoExFlagsOffset - sizeof(int)) == 0
                    ? SessionLockedFromFlags(Marshal.ReadInt32(buffer, WtsInfoExFlagsOffset))
                    : null;
            }

            return SessionLockedFromFlags(Marshal.ReadInt32(buffer, WtsInfoExFlagsOffset)) ?? IsLogonUiRunning(sessionId);
        }
        finally
        {
            WTSFreeMemory(buffer);
        }
    }

    // WTS_SESSIONSTATE_LOCK (0) and WTS_SESSIONSTATE_UNLOCK (1); anything else is unknown.
    // (Windows 7 had the two the other way round; this app needs Windows 10.)
    internal static bool? SessionLockedFromFlags(int sessionFlags) => sessionFlags switch
    {
        0 => true,
        1 => false,
        _ => null
    };

    // The fallback: the lock screen's credential UI runs in the session only while it is locked.
    private static bool IsLogonUiRunning(uint sessionId)
    {
        var processes = Process.GetProcessesByName("LogonUI");
        try
        {
            return processes.Any(process => process.SessionId == sessionId);
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetWindowText(IntPtr handle, StringBuilder text, int count);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetLastInputInfo(ref LastInputInfo lastInputInfo);

    [DllImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW", SetLastError = true)]
    private static extern bool WTSQuerySessionInformation(
        IntPtr server,
        uint sessionId,
        WtsInfoClass infoClass,
        out IntPtr buffer,
        out uint bytesReturned);

    [DllImport("wtsapi32.dll")]
    private static extern void WTSFreeMemory(IntPtr buffer);

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public uint Size;
        public uint Time;
    }

    private enum WtsInfoClass
    {
        UserName = 5,
        DomainName = 7,
        ConnectState = 8,
        ClientProtocolType = 16,
        SessionInfoEx = 25
    }

    // WTSINFOEXW: a DWORD Level, then the level 1 data, which holds LARGE_INTEGERs and so
    // starts at 8: SessionId, SessionState, then SessionFlags.
    private const int WtsInfoExFlagsOffset = 16;
}
