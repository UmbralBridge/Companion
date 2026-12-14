using Microsoft.Win32;
using Windows.Media.Control;

namespace HASS.Agent.Companion.PrivateAccess;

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

    internal static (GlobalSystemMediaTransportControlsSession? Session, bool? Playing, string? Type)
        ReadMedia(GlobalSystemMediaTransportControlsSessionManager? manager)
    {
        if (manager is null) return default;
        try
        {
            var current = manager.GetCurrentSession();
            GlobalSystemMediaTransportControlsSession? active = null;
            string? activeType = null;
            bool? playing = false;
            static string Kind(Windows.Media.MediaPlaybackType? type) => type switch
            {
                Windows.Media.MediaPlaybackType.Music => "music",
                Windows.Media.MediaPlaybackType.Video => "video",
                _ => "unknown"
            };
            var sessions = manager.GetSessions();
            foreach (var session in current is null ? sessions.AsEnumerable() : sessions.Prepend(current).Distinct())
            {
                var info = session.GetPlaybackInfo();
                if (info is null || info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Changing)
                    playing = null;
                else if (info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                {
                    var type = Kind(info.PlaybackType);
                    if (type == "video") return (session, true, type);
                    if (active is null || (activeType == "music" && type != "music"))
                        (active, activeType) = (session, type);
                }
            }
            if (active is not null) return (active, true, activeType);
            var paused = current?.GetPlaybackInfo();
            return (current, playing, paused?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused
                ? Kind(paused.PlaybackType) : null);
        }
        catch (Exception) { return default; }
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
