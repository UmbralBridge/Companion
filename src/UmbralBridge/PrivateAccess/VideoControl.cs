using System.Runtime.InteropServices;

namespace UmbralBridge.Companion.PrivateAccess;

// Only target the foreground window of a process with a video decoder in this session.
internal readonly record struct VideoControl(IntPtr Window, uint ProcessId)
{
    internal bool Available => Window != IntPtr.Zero && ProcessId != 0;

    // Windows can keep a paused browser session current while another player decodes video.
    internal static VideoControl Foreground(Dictionary<string, long>? counters)
    {
        if (counters is null || counters.Count == 0) return default;
        var target = Current();
        return target.Matches(counters) ? target : default;
    }

    internal bool Matches(Dictionary<string, long> counters)
    {
        var prefix = $"pid_{ProcessId}_";
        return Available && counters.Any(entry => entry.Value > 0 &&
            entry.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    private static VideoControl Current()
    {
        var window = GetForegroundWindow();
        GetWindowThreadProcessId(window, out var pid);
        return new(window, pid);
    }

    internal string? Caption()
    {
        // Never follow a window handle that has been reassigned to a different process.
        GetWindowThreadProcessId(Window, out var pid);
        if (pid != ProcessId) return null;
        var text = new System.Text.StringBuilder(512);
        GetWindowText(Window, text, text.Capacity);
        GetWindowThreadProcessId(Window, out pid);
        return pid == ProcessId ? text.ToString() : null;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, System.Text.StringBuilder text, int length);

    internal bool Toggle()
    {
        const uint wmAppCommand = 0x0319;
        const int mediaPlayPause = 14;
        const uint abortIfHung = 2;
        if (!Available || Current() != this) return false;
        return SendMessageTimeout(Window, wmAppCommand, Window, (IntPtr)(mediaPlayPause << 16),
            abortIfHung, 700, out var handled) != IntPtr.Zero && handled != IntPtr.Zero;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);

    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr source,
        IntPtr data, uint flags, uint timeout, out IntPtr handled);
}
