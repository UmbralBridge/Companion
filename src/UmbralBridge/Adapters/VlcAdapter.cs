using UmbralBridge.AdapterSdk;

namespace UmbralBridge.Companion.PrivateAccess;

// A binding is valid for one local VLC process and one connection. No credentials in IPC.
internal sealed class VlcAdapter(IVlcTransport transport, bool control, LocalAdapter? local = null)
{
    private static readonly Lazy<Package> Module = new(() =>
    {
        var path = Path.Combine(AppContext.BaseDirectory, "OfficialAdapters", "vlc.json");
        var package = Protocol.Decode<Package>(AdapterCatalog.Read(path, Protocol.MaxEnvelope));
        if (Protocol.Fingerprint(package) != OfficialDigest) throw new InvalidDataException("Unrecognized VLC package");
        return package;
    });
    private const string OfficialDigest = "AB8C91090AD73CAF3F465AB8B8953AB18E8F94C25F5E4C96E2E86301386E62F0";
    private readonly Grant _grant = new(local?.Digest ?? OfficialDigest,
        control ? new[] { "observe", "play", "pause" }.Intersect(local?.Module.Manifest.Capabilities ?? ["observe","play","pause"]).ToArray() : ["observe"]);
    internal static Manifest Official => Module.Value.Manifest;
    internal int Pid => transport.Pid;
    internal bool Exited => transport.Exited;
    public bool ControlAllowed => control;
    public string Alias { get; set; } = "";
    private string? _session;
    private int _item = -1;
    private Response? _cached;

    internal void Clear()
    {
        _session = null;
        _item = -1;
        _cached = null;
    }

    private async Task<Response> InvokeAsync(string id, VlcTrack track, Command? command, CancellationToken token)
    {
        var request = new Request(Protocol.Version, id, track.State, track.Kind, command);
        return await AdapterClient.InvokeAsync(new(local?.Module ?? Module.Value, _grant, request), token);
    }

    internal async Task<Player?> SampleAsync(Func<bool> allowed, bool shareTitle, CancellationToken token)
    {
        try
        {
            if (!allowed() || await transport.ReadAsync(VlcOperation.Observe, allowed, token) is not { } track)
            {
                Clear();
                return null;
            }
            if (track.Item != _item) Clear();
            _item = track.Item;
            var id = _session ??= Guid.NewGuid().ToString("N");
            if (_cached?.State != track.State || _cached.Kind != track.Kind)
                _cached = await InvokeAsync(id, track, null, token);
            if (!allowed() || _cached.State != track.State || _cached.Kind != track.Kind) { Clear(); return null; }
            var playing = track.State == "playing";
            bool can = _cached.Capabilities.Contains(playing ? "pause" : "play");
            return new(id, string.IsNullOrEmpty(Alias) ? "VLC" : "VLC · " + Alias, track.Kind, playing, can)
            {
                Title = shareTitle ? track.Title : "",
                SourcePid = transport.Pid,
                SetPlaying = can ? (play, ct) => SetAsync(id, play, allowed, ct) : null
            };
        }
        catch (Exception) { Clear(); return null; }
    }

    private async Task<bool> SetAsync(string id, bool play, Func<bool> available, CancellationToken token)
    {
        bool Allowed() => !token.IsCancellationRequested && _session == id && available();
        if (!control || !Allowed() || _cached is not { } snapshot) return false;
        var expected = play ? "paused" : "playing";
        if (snapshot.State != expected) return false;
        await InvokeAsync(id, new(_item, expected, snapshot.Kind, ""), new(play ? "play" : "pause"), token);
        var before = await transport.ReadAsync(VlcOperation.Observe, Allowed, token);
        if (!Allowed() || before?.Item != _item || before.State != expected) return false;
        var result = await transport.ReadAsync(play ? VlcOperation.Play : VlcOperation.Pause, Allowed, token);
        for (int i = 0; i < 5 && Allowed() && result?.Item == _item; i++)
        {
            if (result.State == (play ? "playing" : "paused")) return true;
            await Task.Delay(65, token);
            result = await transport.ReadAsync(VlcOperation.Observe, Allowed, token);
        }
        return false;
    }
}

internal sealed class VlcBindings
{
    // Replacing or removing a binding revokes every previously issued control.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, VlcAdapter> _bindings = new();
    internal LocalAdapter? Selected { get; private set; }
    internal void Reset(LocalAdapter? local = null)
    {
        _bindings.Clear();
        Selected = local;
    }
    public IEnumerable<KeyValuePair<int, VlcAdapter>> Instances => _bindings.OrderBy(p => p.Key);
    public bool Configured => !_bindings.IsEmpty;
    public bool RemoveExited()
    {
        bool changed = false;
        foreach (var pair in _bindings)
            if (pair.Value.Exited) changed |= _bindings.TryRemove(pair);
        return changed;
    }

    public void Remove(int port) => _bindings.TryRemove(port, out _);
    public void Set(int port, IVlcTransport transport, bool control, string alias = "") => _bindings[port] = new(transport, control, Selected) { Alias = alias };
    public void Clear() { foreach (var source in _bindings.Values) source.Clear(); }

    public async Task<Player[]> SampleAsync(bool shareTitle, Func<bool> available, CancellationToken token)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(token);
        // Allow for the first start of the self-contained worker under load.
        budget.CancelAfter(2400);
        var players = await Task.WhenAll(_bindings.ToArray().Take(4).Select(pair =>
            pair.Value.SampleAsync(() => _bindings.TryGetValue(pair.Key, out var current) &&
                current == pair.Value && available(), shareTitle, budget.Token)));
        return players.OfType<Player>().GroupBy(p => p.SourcePid).Where(g => g.Count() == 1).Select(g => g.Single()).ToArray();
    }
}
