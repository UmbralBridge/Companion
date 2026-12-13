using Microsoft.Win32;
using Windows.Media.Control;

namespace HASS.Agent.Companion.PrivateAccess;

internal sealed class PcActivity
{
    private long? _lastPlayback;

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

    internal static bool? Playing(GlobalSystemMediaTransportControlsSessionManager? manager, bool music)
    {
        if (manager is null) return null;
        bool? result = false;
        try
        {
            foreach (var session in manager.GetSessions())
            {
                var info = session.GetPlaybackInfo();
                if (info?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                {
                    if (music || info.PlaybackType != Windows.Media.MediaPlaybackType.Music) return true;
                }
                else if (info is null || info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Changing)
                {
                    result = null;
                }
            }
        }
        catch (Exception) { return null; }
        return result;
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
        SystemEvents.SessionEnding += Ending;
    }

    private void PowerChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend) Signal("suspending");
        if (e.Mode == PowerModes.Resume) Signal("resuming");
    }

    private void Ending(object sender, SessionEndingEventArgs e)
    {
        if (e.Reason == SessionEndReasons.SystemShutdown) Signal("shutting_down");
    }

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
        SystemEvents.SessionEnding -= Ending;
        lock (_gate)
        {
            _disposed = true;
            _wake.Dispose();
        }
    }
}
