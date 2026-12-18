using System.Diagnostics;

namespace UmbralBridge.Companion.PrivateAccess;

// Opt-in, observational only. Audio activity alone does not grant playback control.
internal sealed class AudioPlayers(AudioPlayback audio) : IMediaProvider
{
    private readonly Dictionary<(int Pid, long Started), string> _ids = [];
    public void Clear() => _ids.Clear();

    public bool? Collect(string foreground, List<Player> players)
    {
        var sources = new List<(int Pid, long Started, string Name)>();
        using var current = Process.GetCurrentProcess();
        foreach (var pid in audio.Sustained)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                if (process.SessionId == current.SessionId)
                    sources.Add((pid, process.StartTime.Ticks, process.ProcessName));
            }
            catch (Exception) { /* Exited or protected. */ }
        }
        return Merge(sources, players);
    }

    internal bool Merge(List<(int Pid, long Started, string Name)> sources, List<Player> players)
    {
        HashSet<(int, long)> active = [];
        var known = players.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (pid, started, name) in sources)
        {
            if (name.ToLowerInvariant() is not ("vlc" or "foobar2000") || known.Contains(name) ||
                players.Any(p => p.Decoder.ProcessId == pid)) continue;
            var key = (pid, started);
            if (!active.Add(key)) continue;
            if (!_ids.TryGetValue(key, out var id)) _ids[key] = id = Guid.NewGuid().ToString("N");
            // VLC may also be decoding software video. Do not invent a title or type.
            players.Add(new(id, MediaSessions.Label(name), name.Equals("vlc", StringComparison.OrdinalIgnoreCase)
                ? "unknown" : "music", true, false));
        }
        foreach (var old in _ids.Keys.Except(active).ToArray()) _ids.Remove(old);
        return active.Count > 0;
    }
}
