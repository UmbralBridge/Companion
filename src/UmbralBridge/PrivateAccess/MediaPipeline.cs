using Windows.Media.Control;
using UmbralBridge.Companion.SystemStatus;

namespace UmbralBridge.Companion.PrivateAccess;

// Own all sampling state for exactly one authenticated desktop connection.
internal sealed class MediaPipeline
{
    private readonly MediaSessions sessions = new();
    private readonly AudioPlayback audio = new();
    private readonly VideoPlayback video = new();
    private readonly AudioPlayers audioPlayers;
    internal readonly MediaEngine Engine;
#if UMBRAL_ADAPTERS
    internal VlcBindings? Vlc { get; init; }
#endif
    private Task<(Dictionary<string, long>? Video, HashSet<int>? Audio)>? probe;

    // Buffered sound and GPU counters may still advance just after a confirmed pause.
    internal static void ExcludeAdapterSources(IEnumerable<Player> players, Dictionary<string, long>? video, HashSet<int>? audio)
    {
        foreach (var player in players)
        {
            if (player.SourcePid <= 0) continue;
            audio?.Remove(player.SourcePid);
            if (video is null) continue;
            var prefix = $"pid_{player.SourcePid}_";
            foreach (var key in video.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray())
                video.Remove(key);
        }
    }

    internal MediaPipeline(GlobalSystemMediaTransportControlsSessionManager? manager, params IMediaProvider[] additional)
    {
        Engine = new MediaEngine([new WindowsSessions(manager, sessions), .. additional]);
        audioPlayers = new(audio);
    }

    internal async Task<(bool Unlocked, string Title, string Process, Player[] Listed, int Count,
        PlaybackState Playback, Player? Selected)> SampleAsync(bool unlocked, string title, string process,
        bool supportsSessions, bool audioFallback, bool music, PrivateRules rules, Func<bool> available, CancellationToken token)
    {
        bool? native = null;
        List<Player> players = unlocked ? Engine.Collect(process, out native) : [];
#if UMBRAL_ADAPTERS
        if (!unlocked) Vlc?.Clear();
        else if (Vlc is { Configured: true })
        {
            // An unscoped fallback must not bypass a read-only grant on the same player.
            if (players.RemoveAll(p => p.Name.Equals("VLC", StringComparison.OrdinalIgnoreCase)) > 0)
                native = players.Any(p => p.Playing);
            var bound = await Vlc.SampleAsync(rules.SendMedia, available, token);
            players.AddRange(bound);
            if (bound.Any()) native = native == true || bound.Any(p => p.Playing);
        }
        else Vlc?.Clear();
#endif
        var kind = players.Where(p => p.Playing).OrderByDescending(p => p.Kind == "video")
            .ThenByDescending(p => p.Kind != "music").FirstOrDefault()?.Kind;
        bool? decoding = false, audible = false;

        Dictionary<string, long>? decoders = null;
        if (unlocked)
        {
            var checkAudio = audioFallback;
            // Never let a slow driver stall the reporting loop or queue more probes.
            var ready = probe is null || probe.IsCompleted;
            if (ready)
                probe = Task.Run(() => (VideoPlayback.ReadCounters(), checkAudio ? AudioPlayback.ReadSources() : null));
            if (ready && probe is not null && await Task.WhenAny(probe, Task.Delay(800, token)) == probe)
            {
                var sample = await probe;
                ExcludeAdapterSources(players, sample.Video, sample.Audio);
                decoders = sample.Video;
                var now = Environment.TickCount64;
                decoding = video.Sample(sample.Video, now);
                var sound = audio.Sample(sample.Audio, now);
                if (checkAudio) audible = sound;
            }
            else decoding = null;
            unlocked = available();
        }
        if (!unlocked || !audioFallback) audioPlayers.Clear();
        if (!unlocked)
        {
            video.Reset();
            audio.Sample(null, Environment.TickCount64);
        }
        var target = unlocked ? VideoControl.Foreground(decoders) : default;
        if (target.Available)
        {
            (title, process) = SystemMetricsService.ReadActiveWindow();
            if (VideoControl.Foreground(decoders) != target) target = default;
        }
        if (unlocked && decoders is not null)
            sessions.UpdateDecoders(players, target, process, video.IsDecoding,
                window => window.Matches(decoders) ? window.Caption() : null,
                rules.SendMedia && rules.SendWindow);
        if (unlocked && audioFallback && audible == true)
        {
            audioPlayers.Collect(process, players);
            if (native != true && players.Any(p => p.Playing && p.Kind == "music"))
            {
                native = true;
                kind = "music";
            }
        }
#if UMBRAL_ADAPTERS
        if (Vlc is { Configured: true })
            players.RemoveAll(p => p.SourcePid == 0 && p.Name.Equals("VLC", StringComparison.OrdinalIgnoreCase));
#endif
        var ranked = sessions.Rank(players);
        var listed = ranked.Take(16).ToArray();
        var playback = unlocked ? PlaybackState.Resolve(native, kind ?? listed.FirstOrDefault()?.Kind, decoding, audible, music) : default;
        var selected = MediaSessions.Primary(listed, playback.Playing, decoding);
        if (unlocked && available())
        {
            using var metadata = CancellationTokenSource.CreateLinkedTokenSource(token);
            metadata.CancelAfter(800);
            await Task.WhenAll(listed.Where(p => p == selected || (supportsSessions && rules.SendMedia))
                .Select(p => p.ReadTitleAsync(metadata.Token)));
        }
        unlocked = unlocked && available();
        if (!unlocked)
        {
            Engine.Clear();
#if UMBRAL_ADAPTERS
            Vlc?.Clear();
#endif
            audioPlayers.Clear();
            video.Reset();
            audio.Sample(null, Environment.TickCount64);
            selected = null;
            playback = default;
        }
        var shareSessions = supportsSessions && unlocked;
        if (shareSessions) Engine.Observe(listed);
        return (unlocked, title, process, unlocked ? listed : [], unlocked ? ranked.Length : 0, playback, selected);
    }
}
