using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace UmbralBridge.Companion.PrivateAccess;

internal sealed record Player(string Id, string Name, string Kind, bool Playing, bool Toggle,
    bool Foreground = false, bool Current = false, Session? Native = null, VideoControl Decoder = default)
{
    // An adapter must implement explicit, identity-bound play/pause for group control.
    internal Func<bool, CancellationToken, Task<bool>>? SetPlaying { get; init; }
    internal int SourcePid { get; init; }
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
        try
        {
            if (SetPlaying is not null) { await SetPlaying(!Playing, token); return; }
            if (Native is null) { Decoder.Toggle(); return; }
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
    private sealed record DecoderSession(string Id, string Name, string CaptionHash);
    private readonly Dictionary<VideoControl, DecoderSession> _decoders = [];
    internal bool HasDecoders => _decoders.Count > 0;

    internal void Clear()
    {
        _ids.Clear();
        _last.Clear();
        _decoders.Clear();
    }

    internal static string Label(string source)
    {
        var name = source.Split('!', 2)[0].Split('\\', '/').Last();
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        // Packaged apps expose Publisher.Product_publisherId!App.
        var suffix = name.LastIndexOf('_');
        if (suffix > 0 && name.Length - suffix == 14 && name[(suffix + 1)..].All(char.IsAsciiLetterOrDigit))
        {
            name = name[..suffix];
            var dot = name.IndexOf('.');
            if (dot >= 0 && dot + 1 < name.Length) name = name[(dot + 1)..];
            if (name.Length > 6 && name.EndsWith("modern", StringComparison.OrdinalIgnoreCase)
                && char.IsAsciiDigit(name[^7])) name = name[..^6];
        }
        if (name.Length <= 3 && name.All(char.IsAsciiLetter)) name = name.ToUpperInvariant();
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
                    var explicitControl = info.PlaybackStatus == Status.Playing ? info.Controls.IsPauseEnabled : info.Controls.IsPlayEnabled;
                    players.Add(new(id, name, kind, info.PlaybackStatus == Status.Playing,
                        info.Controls.IsPlayPauseToggleEnabled || explicitControl, name.Length > 0 &&
                        name.Equals(process, StringComparison.OrdinalIgnoreCase), session.Equals(current), session)
                    {
                        SetPlaying = explicitControl
                            ? (play, token) => SetNativeAsync(session, play, token) : null
                    });
                }
                catch (Exception) { native = null; }
            }
            if (players.Any(p => p.Playing)) native = true;
        }
        catch (Exception) { native = null; _ids.Clear(); players.Clear(); }
        return players;
    }

    private static async Task<bool> SetNativeAsync(Session session, bool play, CancellationToken token)
    {
        var info = session.GetPlaybackInfo();
        if (info?.PlaybackStatus != (play ? Status.Paused : Status.Playing)) return false;
        if (play && info.Controls.IsPlayEnabled) return await session.TryPlayAsync().AsTask(token);
        if (!play && info.Controls.IsPauseEnabled) return await session.TryPauseAsync().AsTask(token);
        return false;
    }

    internal static string ContentTitle(string caption, string player)
    {
        var split = caption.LastIndexOf(" - ", StringComparison.Ordinal);
        if (split <= 0 || player.Length == 0) return caption;
        var tail = caption[(split + 3)..].Trim();
        return tail.Equals(player, StringComparison.OrdinalIgnoreCase) ||
            tail.EndsWith(" " + player, StringComparison.OrdinalIgnoreCase) ? caption[..split] : caption;
    }

    internal void UpdateDecoders(List<Player> players, VideoControl foreground, string process,
        Func<VideoControl, bool> advancing, Func<VideoControl, string?> caption, bool shareCaption)
    {
        // GPU counters identify a process, not individual windows within that process.
        var targets = _decoders.Keys.ToList();
        if (foreground.Available && !_decoders.ContainsKey(foreground) && advancing(foreground))
        {
            foreach (var old in targets.Where(t => t.ProcessId == foreground.ProcessId))
                _decoders.Remove(old);
            targets.RemoveAll(t => t.ProcessId == foreground.ProcessId);
            targets.Add(foreground);
        }
        foreach (var target in targets)
        {
            var focused = target == foreground;
            _decoders.TryGetValue(target, out var previous);
            var name = focused ? Label(process) : previous!.Name;
            var text = caption(target);
            if (text is null || name.Length == 0 || (!focused && string.IsNullOrWhiteSpace(text)) ||
                players.Any(p => p.SourcePid > 0 ? p.SourcePid == target.ProcessId :
                    !p.Decoder.Available && p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                _decoders.Remove(target);
                continue;
            }
            var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(text)));
            var playing = advancing(target);
            if (previous?.CaptionHash != hash)
            {
                _decoders.Remove(target);
                if (!focused || !playing) continue;
                previous = new(Guid.NewGuid().ToString("N"), name, hash);
                _decoders[target] = previous;
            }
            players.Add(new(previous.Id, name, "video", playing, focused, focused, Decoder: target)
            {
                Title = shareCaption ? ContentTitle(text, name) : ""
            });
        }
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
