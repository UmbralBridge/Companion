using Windows.Media.Control;

namespace UmbralBridge.Companion.PrivateAccess;

// Per unlocked connection. Providers return stable opaque IDs, never titles as keys.
// Claim only sources not already represented by higher priority providers.
internal interface IMediaProvider
{
    bool? Collect(string foreground, List<Player> players);
    void Clear();
}

internal sealed class WindowsSessions(GlobalSystemMediaTransportControlsSessionManager? manager,
    MediaSessions tracker) : IMediaProvider
{
    public bool? Collect(string foreground, List<Player> players)
    {
        players.AddRange(tracker.Read(manager, foreground, out var playing));
        return playing;
    }
    public void Clear() => tracker.Clear();
}

internal sealed class MediaEngine(params IMediaProvider[] providers)
{
    private readonly HashSet<string> _paused = [];
    private readonly HashSet<string> _awaitingPause = [];
    private Dictionary<string, Player> _current = [];

    internal List<Player> Collect(string foreground, out bool? playing)
    {
        playing = false;
        List<Player> players = [];
        foreach (var provider in providers)
        {
            var start = players.Count;
            try { playing |= provider.Collect(foreground, players); }
            catch (Exception)
            {
                players.RemoveRange(start, players.Count - start);
                if (playing != true) playing = null;
            }
        }
        var duplicates = players.GroupBy(p => p.Id).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        players.RemoveAll(p => duplicates.Contains(p.Id));
        return players;
    }

    internal void Clear()
    {
        _paused.Clear();
        _awaitingPause.Clear();
        _current.Clear();
        foreach (var provider in providers) provider.Clear();
    }

    internal void Observe(Player[] listed)
    {
        _current = listed.ToDictionary(p => p.Id, p => p with { Title = "" });
        _paused.UnionWith(_awaitingPause);
        _awaitingPause.Clear();
        _paused.RemoveWhere(id => !_current.TryGetValue(id, out var p) || p.Playing || !Eligible(p));
    }

    private static bool Eligible(Player p) => p.Toggle && p.SetPlaying is not null;
    internal bool CanResume(Player p) => !p.Playing && _paused.Contains(p.Id);

    internal async Task ExecuteAsync(string[] ids, bool resume, Func<bool> available, CancellationToken token)
    {
        if (ids.Length is < 1 or > 16 || ids.Distinct().Count() != ids.Length) return;
        // Every member is addressed separately. Never issue a global media key.
        var results = await Task.WhenAll(ids.Select(async id =>
        {
            if (!_current.TryGetValue(id, out var p) || !Eligible(p) || p.Playing == resume ||
                (resume && !CanResume(p)) || token.IsCancellationRequested || !available()) return false;
            try
            {
                return await p.SetPlaying!(resume, token).WaitAsync(token);
            }
            catch (Exception) { return false; }
        }));
        for (int i = 0; i < ids.Length; i++)
        {
            if (!results[i]) continue;
            if (resume) _paused.Remove(ids[i]);
            else _awaitingPause.Add(ids[i]);
        }
    }
}
