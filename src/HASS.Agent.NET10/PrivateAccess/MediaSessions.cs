using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace HASS.Agent.Companion.PrivateAccess;

internal sealed record Player(string Id, string Name, string Kind, bool Playing, bool Toggle,
    bool Foreground = false, bool Current = false, Session? Native = null, VideoControl Decoder = default)
{
    internal string State => Playing ? "playing" : "paused";
    internal string Title { get; set; } = "";

    internal async Task ReadTitleAsync(CancellationToken token)
    {
        if (Native is null) return;
        try
        {
            var data = await Native.TryGetMediaPropertiesAsync().AsTask(token);
            Title = data.Title ?? "";
        }
        catch (Exception) { /* Metadata is optional, including when the player exits. */ }
    }

    internal async Task ToggleAsync(CancellationToken token)
    {
        if (!Toggle) return;
        if (Native is null) { Decoder.Toggle(); return; }
        try
        {
            var info = Native.GetPlaybackInfo();
            if (info?.Controls.IsPlayPauseToggleEnabled == true &&
                info.PlaybackStatus == (Playing ? Status.Playing : Status.Paused))
                await Native.TryTogglePlayPauseAsync().AsTask(token);
        }
        catch (Exception) when (!token.IsCancellationRequested) { /* Session disappeared. */ }
    }
}

// Per connection. Keep only identities and recency between reports, never titles.
internal sealed class MediaSessions
{
    private readonly Dictionary<Session, string> _ids = [];
    private readonly Dictionary<string, long> _last = [];
    private long _sequence;
    private VideoControl _decoder;
    private string? _decoderId;

    internal void Clear()
    {
        _ids.Clear();
        _last.Clear();
        _decoder = default;
        _decoderId = null;
    }

    internal static string Label(string source)
    {
        var name = source.Split('!', 2)[0].Split('\\', '/').Last();
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        return Clip(new string(name.Where(c => !char.IsControl(c)).ToArray()).Trim(), 64);
    }

    internal static string Clip(string value, int limit) => value.Length <= limit ? value :
        value[..(char.IsHighSurrogate(value[limit - 1]) ? limit - 1 : limit)];

    internal List<Player> Read(GlobalSystemMediaTransportControlsSessionManager? manager,
        string process, out bool? native)
    {
        native = null;
        var players = new List<Player>();
        if (manager is null) return players;
        try
        {
            var current = manager.GetCurrentSession();
            var sessions = manager.GetSessions().Distinct().ToArray();
            if (current is not null && !sessions.Contains(current))
            {
                // Some providers return a separate wrapper for the current session.
                var matches = sessions.Where(s => s.SourceAppUserModelId == current.SourceAppUserModelId).Take(2).ToArray();
                current = matches.Length == 1 ? matches[0] : null;
            }
            foreach (var old in _ids.Keys.Where(s => !sessions.Contains(s)).ToArray()) _ids.Remove(old);
            native = false;
            foreach (var session in sessions)
            {
                try
                {
                    var info = session.GetPlaybackInfo();
                    if (info is null || info.PlaybackStatus == Status.Changing) { native = null; continue; }
                    if (info.PlaybackStatus is not (Status.Playing or Status.Paused)) continue;
                    var kind = info.PlaybackType switch
                    {
                        Windows.Media.MediaPlaybackType.Video => "video",
                        Windows.Media.MediaPlaybackType.Music => "music",
                        _ => "unknown"
                    };
                    if (!_ids.TryGetValue(session, out var id)) _ids[session] = id = Guid.NewGuid().ToString("N");
                    var name = Label(session.SourceAppUserModelId);
                    players.Add(new(id, name, kind, info.PlaybackStatus == Status.Playing,
                        info.Controls.IsPlayPauseToggleEnabled, name.Length > 0 &&
                        name.Equals(process, StringComparison.OrdinalIgnoreCase), session.Equals(current), session));
                }
                catch (Exception) { native = null; }
            }
            if (players.Any(p => p.Playing)) native = true;
        }
        catch (Exception) { native = null; _ids.Clear(); players.Clear(); }
        return players;
    }

    internal void AddDecoder(List<Player> players, VideoControl target, bool? decoding, string process)
    {
        var hasNative = players.Any(p => p.Foreground);
        if (target != _decoder || !target.Available || hasNative)
        {
            _decoderId = null;
            _decoder = target;
        }
        if (!target.Available || hasNative || decoding is null) return;
        if (decoding.Value) _decoderId ??= Guid.NewGuid().ToString("N");
        if (_decoderId is not null)
            players.Add(new(_decoderId, Label(process), "video", decoding.Value, true, true, Decoder: target));
    }

    internal Player[] Rank(List<Player> players)
    {
        foreach (var id in _last.Keys.Where(id => players.All(p => p.Id != id)).ToArray()) _last.Remove(id);
        var ranked = players.OrderByDescending(p => p.Playing)
            .ThenByDescending(p => p.Playing && p.Kind == "video")
            .ThenByDescending(p => p.Foreground)
            .ThenByDescending(p => _last.GetValueOrDefault(p.Id))
            .ThenByDescending(p => p.Current).ToArray();
        foreach (var p in ranked.Reverse().Where(p => p.Playing)) _last[p.Id] = ++_sequence;
        return ranked;
    }

    internal static Player? Primary(Player[] ranked, bool? playing, bool? decoding)
    {
        var first = ranked.FirstOrDefault();
        // A background decoder or sustained audio may have no controllable player.
        if (playing == true && (first?.Playing != true || (decoding == true && first.Kind != "video")))
            return null;
        return first;
    }

    internal static Player? Command(IEnumerable<Player> players, string? id) =>
        players.FirstOrDefault(p => p.Id == id && p.Toggle);
}
