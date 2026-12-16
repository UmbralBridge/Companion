using System.Runtime.InteropServices;

namespace HASS.Agent.Companion.PowerService;

// Private real-time ETW session. No file, event log scans or ACL changes.
// The explicit offsets below describe EVENT_RECORD on Windows x64.
internal sealed class PowerTrace(Action<string> signal) : IDisposable
{
    private static readonly Guid Init = new("206f6dea-d3c5-4d10-bc72-989f03c8b84b");
    private static readonly Guid SessionId = new("e38051b9-fc36-4541-9e48-2586eb7d44fd");
    private const string Session = "HASS.Agent.NET10.Power.Wininit";
    private const string Api = "sechost.dll";
    private EventCallback? callback;
    private ulong id, reader = ulong.MaxValue;
    private bool started;
    private Thread? processing;

    [StructLayout(LayoutKind.Sequential, Size = 4216)]
    private struct Properties
    {
        internal uint Size, ProviderId;
        internal ulong HistoricalContext, Timestamp;
        internal Guid Guid;
        internal uint Clock, Flags, BufferKB, Minimum, Maximum, MaxFile, Mode, FlushTimer, EnableFlags,
            AgeLimit, NumberBuffers, FreeBuffers, EventsLost, BuffersWritten, LogLost, RealTimeLost;
        internal nint ThreadId;
        internal uint FileOffset, NameOffset;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Options { internal uint Mode; internal nint Event, Context, Buffer, BufferContext; }
    [StructLayout(LayoutKind.Sequential)]
    private struct EnableParams { internal uint Version, Property, Flags; internal Guid Source; internal nint Filters; internal uint Count; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Filter { internal ulong Ptr; internal uint Size, Type; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Descriptor { internal ushort Id; internal byte Version, Channel, Level, Opcode; internal ushort Task; internal ulong Keyword; }
    [StructLayout(LayoutKind.Explicit, Size=112)]
    private struct Record
    {
        [FieldOffset(24)] internal Guid Provider;
        [FieldOffset(40)] internal Descriptor Event;
        [FieldOffset(86)] internal ushort Length;
        [FieldOffset(96)] internal nint Data;
    }
    private delegate void EventCallback(in Record record);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Api, ExactSpelling=true, CharSet=CharSet.Unicode)]
    private static extern uint StartTraceW(out ulong handle, string name, ref Properties props);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Api, ExactSpelling=true)] private static extern uint ControlTraceW(ulong id, nint name, ref Properties props, uint code);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Api)] private static extern uint EnableTraceEx2(ulong id, in Guid provider, uint code, byte level, ulong any, ulong all, uint timeout, ref EnableParams p);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Api, ExactSpelling=true, CharSet=CharSet.Unicode, SetLastError=true)]
    private static extern ulong OpenTraceFromRealTimeLogger(string name, ref Options options, nint header);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Api)] private static extern uint ProcessTrace(in ulong handle, uint count, nint from, nint to);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Api)] private static extern uint CloseTrace(ulong handle);

    private static Properties Props() => new() { Size = (uint)Marshal.SizeOf<Properties>(), Guid = SessionId,
        Clock = 1, Flags = 0x20000, BufferKB = 16, Mode = 0x100, FlushTimer = 1, NameOffset = 120 };

    internal bool Start()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621) || IntPtr.Size != 8) return false;
        var props = Props();
        if (StartTraceW(out id, Session, ref props) != 0) return false;
        started = true;
        callback = Capture;
        var options = new Options { Event = Marshal.GetFunctionPointerForDelegate(callback) };
        reader = OpenTraceFromRealTimeLogger(Session, ref options, 0);
        if (reader is 0 or ulong.MaxValue || !Enable()) return false;
        var handle = reader;
        processing = new Thread(() => ProcessTrace(handle, 1, 0, 0)) { IsBackground = true };
        processing.Start();
        return true;
    }

    private bool Enable()
    {
        // EVENT_FILTER_EVENT_ID: include, reserved, count=1, id=55.
        var buffer = Marshal.AllocHGlobal(24);
        try
        {
            Marshal.WriteInt64(buffer, 16, 0x003700010001);
            var filter = new Filter { Ptr = (ulong)(buffer + 16), Size = 6, Type = 0x80000200 };
            Marshal.StructureToPtr(filter, buffer, false);
            var p = new EnableParams { Version = 2, Source = SessionId, Filters = buffer, Count = 1 };
            return EnableTraceEx2(id, Init, 1, 4, 0x10000, 0, 2000, ref p) == 0;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private void Capture(in Record record)
    {
        try
        {
            if (record.Provider != Init || record.Event.Id != 55 || record.Event.Version != 0 ||
                record.Length < 16 || record.Data == 0) return;
            if (Decode((uint)Marshal.ReadInt32(record.Data, 12)) is string reason) signal(reason);
        }
        catch (Exception) { /* No exceptions across the native callback boundary. */ }
    }

    // Match only observed Wininit 55 v0 flags. The second event can arrive
    // during service shutdown, so either event must identify the request.
    // These are requests, never proof that Windows completed the operation.
    internal static string? Decode(uint flags) => flags switch
    {
        0x2008 or 0x8000002B => "shutdown", // Full shutdown
        0x2208 or 0x8000022B => "shutdown", // Fast startup
        0x2004 or 0x80000027 => "restart",
        _ => null
    };

    public void Dispose()
    {
        if (!started) return;
        started = false;
        var props = Props();
        ControlTraceW(id, 0, ref props, 1);
        if (reader is not (0 or ulong.MaxValue)) CloseTrace(reader);
        processing?.Join();
        GC.KeepAlive(callback);
    }
}
