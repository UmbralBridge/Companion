using System.Diagnostics.Eventing.Reader;
using Microsoft.Win32;

namespace UmbralBridge.Companion.PrivateAccess;

internal sealed class PcActivity
{
    private long? _lastPlayback;

    internal string Classify(bool? locked, long? idleSeconds, PlaybackState playback, long now,
        bool hold = false, int idleMinutes = 5)
    {
        // Excluding ongoing music is a preference change, not a pause.
        if (playback.Playing == true && playback.CountsAsActivity == false) _lastPlayback = null;
        return Classify(locked, idleSeconds, playback.CountsAsActivity, now, hold, idleMinutes);
    }

    internal string Classify(bool? locked, long? idleSeconds, bool? playing, long now,
        bool hold = false, int idleMinutes = 5)
    {
        if (locked != false)
        {
            _lastPlayback = null;
            return locked == true ? "locked" : "unknown";
        }
        if (playing == true)
        {
            _lastPlayback = now;
            return "playing";
        }
        if (hold) return "held";
        if (idleSeconds < idleMinutes * 60L) return "active";
        if (_lastPlayback is long last && now - last < 120_000) return "grace";
        return idleSeconds is null || playing is null ? "unknown" : "idle";
    }
}

internal readonly record struct PlaybackState(bool? Playing, string? Type, bool? CountsAsActivity)
{
    internal static PlaybackState Resolve(bool? native, string? type, bool? video, bool? audio, bool music)
    {
        if (video == true) return new(true, "video", true);
        if (native == true)
            return new(true, type ?? "unknown", type != "music" || music);
        if (audio == true) return new(true, "unknown", music);
        var playing = native | video | audio;
        return new(playing, type ?? "unknown", music ? playing : native | video);
    }
}

// Wake the single WebSocket writer without blocking a Windows power notification.
internal sealed class PowerSignals : IDisposable
{
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly object _gate = new();
    private string _state = "awake";
    private long _until;
    private bool _disposed;

    internal PowerSignals()
    {
        SystemEvents.PowerModeChanged += PowerChanged;
    }

    private void PowerChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend) Signal("suspending");
        if (e.Mode == PowerModes.Resume) Signal("resuming");
    }

    internal static string ClassifyEnd(string? kind) => kind?.Trim().ToLowerInvariant() switch
    {
        "apagar" or "apagado" or "power off" or "shutdown" or "shut down" => "shutdown",
        "reinicio" or "reiniciar" or "restart" or "reboot" => "restart",
        _ => "unknown"
    };

    private void Signal(string state)
    {
        lock (_gate)
        {
            if (_disposed) return;
            _state = state;
            _until = Environment.TickCount64 + (state == "resuming" ? 4000 : 15000);
            if (_wake.CurrentCount == 0) _wake.Release();
        }
    }

    internal string State
    {
        get { lock (_gate) return Environment.TickCount64 < _until ? _state : "awake"; }
    }

    internal Task WaitAsync(CancellationToken stop) => _wake.WaitAsync(2000, stop);

    public void Dispose()
    {
        SystemEvents.PowerModeChanged -= PowerChanged;
        lock (_gate)
        {
            _disposed = true;
            _wake.Dispose();
        }
    }
}

// A request can be cancelled. Only WM_ENDSESSION confirms the session is ending.
internal sealed class SessionEndMonitor : IDisposable
{
    private const string Filter = "*[System[Provider[@Name='User32'] and EventID=1074]]";
    private readonly object _gate = new();
    private EventLogWatcher? _watcher;
    private DateTime _cancelledAt = DateTime.MinValue;
    private DateTime _requestedAt = DateTime.MinValue;
    private string _reason = "unknown";

    internal void Start()
    {
        try
        {
            _watcher = new EventLogWatcher(new EventLogQuery("System", PathType.LogName, Filter));
            _watcher.EventRecordWritten += OnRecord;
            _watcher.Enabled = true;
        }
        catch (Exception)
        {
            System.Diagnostics.Trace.WriteLine("Session end subscription unavailable");
            Dispose();
        }
    }

    private void OnRecord(object? sender, EventRecordWrittenEventArgs args)
    {
        using var record = args.EventRecord;
        if (record is null) return;
        try { Read(record); }
        catch (Exception) { System.Diagnostics.Trace.WriteLine("Session end event unavailable"); }
    }

    private void Read(EventRecord record)
    {
        if (record.TimeCreated is DateTime time)
            Observe(time.ToUniversalTime(), record.Properties.ElementAtOrDefault(4)?.Value as string);
    }

    internal void Observe(DateTime utc, string? kind)
    {
        lock (_gate)
        {
            if (utc <= _cancelledAt || utc < _requestedAt) return;
            _requestedAt = utc;
            _reason = PowerSignals.ClassifyEnd(kind);
        }
    }

    internal void Cancel(DateTime utc)
    {
        lock (_gate)
        {
            _cancelledAt = utc;
            _reason = "unknown";
        }
    }

    internal string Recent(DateTime utc)
    {
        lock (_gate)
            return (utc - _requestedAt).TotalSeconds is >= 0 and <= 30 ? _reason : "unknown";
    }

    internal string Confirm(uint flags = 0)
    {
        const uint endSessionLogoff = 0x80000000;
        if ((flags & endSessionLogoff) != 0) return "logoff";
        if (flags != 0) return "unknown";
        var reason = Recent(DateTime.UtcNow);
        if (reason != "unknown") return reason;
        // One final lookup only if the subscription failed or delivery is still pending.
        try
        {
            using var reader = new EventLogReader(new EventLogQuery("System", PathType.LogName, Filter)
                { ReverseDirection = true });
            using var last = reader.ReadEvent(TimeSpan.FromMilliseconds(150));
            if (last is not null) Read(last);
        }
        catch (Exception) { System.Diagnostics.Trace.WriteLine("Session end lookup unavailable"); }
        return Recent(DateTime.UtcNow);
    }

    public void Dispose()
    {
        if (_watcher is null) return;
        _watcher.EventRecordWritten -= OnRecord;
        _watcher.Dispose();
        _watcher = null;
    }
}
