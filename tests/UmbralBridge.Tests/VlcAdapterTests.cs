#if UMBRAL_ADAPTERS
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using UmbralBridge.Companion.PrivateAccess;

namespace UmbralBridge.Companion.Tests;

// Even with a fake transport these tests launch the real AdapterHost under
// the production sampling deadline. Keep unrelated CPU-heavy tests out of that window.
[CollectionDefinition(nameof(VlcHostCollection), DisableParallelization = true)]
public sealed class VlcHostCollection { }

[Collection(nameof(VlcHostCollection))]
public class VlcAdapterTests
{
    [Fact]
    public void Paused_adapter_excludes_only_its_own_delayed_driver_samples()
    {
        var player = new Player("a", "VLC", "video", false, false) { SourcePid = 12 };
        var video = new Dictionary<string, long> { ["PID_12_video"] = 10, ["pid_123_video"] = 20 };
        var audio = new HashSet<int> { 12, 123 };
        MediaPipeline.ExcludeAdapterSources([player], video, audio);
        Assert.Equal(123, Assert.Single(audio));
        Assert.Equal("pid_123_video", Assert.Single(video).Key);
    }

    [Fact]
    public void A_paused_video_does_not_mask_the_playing_song_during_a_decoder_tail()
    {
        var video = new VideoPlayback();
        video.Sample(new() { ["pid_12_video"] = 1 }, 0);
        video.Sample(new() { ["pid_12_video"] = 2 }, 2000);
        var counters = new Dictionary<string, long> { ["pid_12_video"] = 3 };
        var players = new List<Player> {
            new("a", "Video", "video", false, true) { SourcePid = 12 },
            new("b", "Audio", "music", true, true) { SourcePid = 13, Title = "Song" }
        };
        MediaPipeline.ExcludeAdapterSources(players, counters, null);
        var decoding = video.Sample(counters, 4000);
        var ranked = new MediaSessions().Rank(players);
        var selected = MediaSessions.Primary(ranked, true, decoding);
        Assert.Equal("Song", selected?.Title);
        Assert.True(selected?.Toggle);
        Assert.Equal("music", PlaybackState.Resolve(true, selected?.Kind, decoding, false, true).Type);
    }

    [Fact]
    public async Task Closing_a_port_is_distinct_from_a_password_failure()
    {
        using var endpoint = new TcpListener(IPAddress.Loopback, 0);
        endpoint.Start();
        int port = ((IPEndPoint)endpoint.LocalEndpoint).Port;
        endpoint.Stop();
        var source = new VlcTransport(port, "test");
        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            source.ReadAsync(VlcOperation.Observe, () => true, TestContext.Current.CancellationToken));
        Assert.Equal("Private.VlcPortClosed", VlcTransport.FailureKey(error));
        Assert.Equal("Private.VlcTimeout", VlcTransport.FailureKey(new TaskCanceledException()));
        Assert.Equal("Private.VlcFailed", VlcTransport.FailureKey(new IOException()));
    }

    private sealed class Fake(int pid) : IVlcTransport
    {
        public int Pid => pid;
        public VlcTrack? Track = new(9, "playing", "video", "private");
        public int Actions;
        public Task<VlcTrack?> ReadAsync(VlcOperation operation, Func<bool> allowed, CancellationToken token)
        {
            if (!allowed()) return Task.FromResult<VlcTrack?>(null);
            if (operation != VlcOperation.Observe)
            {
                Actions++;
                Track = Track! with { State = operation == VlcOperation.Play ? "playing" : "paused" };
            }
            return Task.FromResult(Track);
        }
    }

    [Fact]
    public async Task PermissionsAndIdentity()
    {
        var token = TestContext.Current.CancellationToken;
        var source = new Fake(1);
        var bindings = new VlcBindings();
        bindings.Set(8080, source, false);
        var first = Assert.Single(await bindings.SampleAsync(false, () => true, token));
        Assert.Empty(first.Title);
        Assert.False(first.Toggle);
        bindings.Set(8080, source, true);
        var second = Assert.Single(await bindings.SampleAsync(true, () => true, token));
        Assert.Equal("private", second.Title);
        Assert.NotEqual(first.Id, second.Id);
        source.Track = source.Track! with { Item = 10 };
        Assert.False(await second.SetPlaying!(false, token));
        var next = Assert.Single(await bindings.SampleAsync(true, () => true, token));
        Assert.NotEqual(second.Id, next.Id);
        bindings.Remove(8080);
        Assert.False(await next.SetPlaying!(false, token));
        Assert.Equal(0, source.Actions);
    }

    private sealed class Generic : IMediaProvider
    {
        public bool? Collect(string foreground, List<Player> players)
        {
            players.Add(new("unscoped", "VLC", "video", true, true));
            return true;
        }
        public void Clear() { }
    }

    [Fact]
    public async Task ReadOnlyBindingTakesPriorityOverGenericVlc()
    {
        var source = new Fake(1);
        var bindings = new VlcBindings();
        bindings.Set(8080, source, false);
        var pipeline = new MediaPipeline(null, new Generic()) { Vlc = bindings };
        async Task<Player[]> Read() => (await pipeline.SampleAsync(true, "", "", true, false, true,
            PrivateRules.Default, () => true, TestContext.Current.CancellationToken)).Listed;
        Assert.False(Assert.Single(await Read()).Toggle);
        source.Track = null;
        Assert.Empty(await Read());
        bindings.Remove(8080);
        Assert.Equal("unscoped", Assert.Single(await Read()).Id);
    }

    [Fact]
    public async Task UntrustedListenerReceivesNoCredentials()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var transport = new VlcTransport(((IPEndPoint)listener.LocalEndpoint).Port, "synthetic");
        var probe = transport.ReadAsync(VlcOperation.Observe, () => true, timeout.Token);
        using var peer = await listener.AcceptTcpClientAsync(timeout.Token);
        Assert.Equal(0, await peer.GetStream().ReadAsync(new byte[1], timeout.Token));
        await Assert.ThrowsAsync<HttpRequestException>(() => probe);
    }

    [Fact]
    public async Task FourSessionsRespectGrantsAndRecoverIndependently()
    {
        var token = TestContext.Current.CancellationToken;
        var sources = Enumerable.Range(1, 4).Select(pid => new Fake(pid)).ToArray();
        var bindings = new VlcBindings();
        var engine = new MediaEngine();
        for (int i = 0; i < sources.Length; i++)
            bindings.Set(8100 + i, sources[i], i != 3, $"Player {i}");
        async Task<Player[]> Read()
        {
            var players = await bindings.SampleAsync(false, () => true, token);
            engine.Observe(players);
            return players;
        }
        var first = await Read();
        Assert.Equal(4, first.Length);
        var ids = first.Select(p => p.Id).ToArray();
        await engine.ExecuteAsync(ids, false, () => true, token);
        var paused = await Read();
        Assert.Equal(3, paused.Count(engine.CanResume));
        Assert.Equal(4, Assert.Single(paused, p => p.Playing).SourcePid);
        var saved = sources[0].Track;
        sources[0].Track = null;
        Assert.Equal(3, (await Read()).Length);
        sources[0].Track = saved;
        var recovered = Assert.Single(await Read(), p => p.SourcePid == 1);
        Assert.DoesNotContain(recovered.Id, ids);
        await engine.ExecuteAsync(ids, true, () => true, token);
        Assert.Equal(1, Assert.Single(await Read(), p => !p.Playing).SourcePid);
        Assert.Equal(0, sources[3].Actions);
        bindings.Reset();
        Assert.Empty(await Read());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TwoLocalInstances(bool mixed)
    {
        var movie = Environment.GetEnvironmentVariable("UMBRAL_VLC_FIXTURE");
        Assert.SkipUnless(movie != null && Path.GetFileName(movie) == "UmbralBridge-Video.mp4" && File.Exists(movie),
            "Requires opt-in synthetic VLC fixture");
        var audio = Environment.GetEnvironmentVariable("UMBRAL_VLC_AUDIO_FIXTURE");
        Assert.SkipUnless(!mixed || (Path.GetFileName(audio) == "UmbralBridge-Audio.mp3" && File.Exists(audio)),
            "Requires opt-in synthetic audio fixture");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var endpoints = new List<(int Port, VlcTransport Source)>();
        var token = timeout.Token;
        var children = new List<Process>();
        var bindings = new VlcBindings();
        try
        {
            for (int i = 0; i < 2; i++)
            {
                using var reserve = new TcpListener(IPAddress.Loopback, 0);
                reserve.Start();
                var port = ((IPEndPoint)reserve.LocalEndpoint).Port;
                reserve.Stop();
                var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
                bool music = mixed && i == 1;
                var info = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    "VideoLAN", "VLC", "vlc.exe")) {
                    UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
                    ArgumentList = { "--ignore-config", "--no-one-instance", "--no-media-library", "--no-metadata-network-access",
                        "--intf=dummy", "--extraintf=http", "--http-host=127.0.0.1", $"--http-port={port}",
                        $"--http-password={password}", music ? "--aout=dummy" : "--no-audio", "--vout=dummy", music ? audio! : movie }
                };
                var proc = Process.Start(info)!;
                children.Add(proc);
                var source = new VlcTransport(port, password);
                endpoints.Add((port, source));
                bindings.Set(port, source, true, $"Player {i}");
                VlcTrack? track = null;
                // VLC can enter "playing" before its stream metadata is available.
                for (int attempt = 0; attempt < 30; attempt++)
                {
                    await Task.Delay(200, token);
                    Assert.False(proc.HasExited, "VLC exited during setup");
                    try { track = await source.ReadAsync(VlcOperation.Observe, () => true, token); }
                    catch (HttpRequestException) when (attempt < 29) { }
                    if (track is { State: "playing", Kind: not "unknown" }) break;
                }
                Assert.Equal(proc.Id, source.Pid);
                Assert.Equal("playing", track?.State);
                Assert.Equal(music ? "music" : "video", track?.Kind);
            }
            var wrongPassword = new VlcTransport(endpoints[0].Port, "wrong-password");
            var rejected = await Assert.ThrowsAsync<HttpRequestException>(() =>
                wrongPassword.ReadAsync(VlcOperation.Observe, () => true, token));
            Assert.Equal("Private.VlcPasswordRejected", VlcTransport.FailureKey(rejected));
            Assert.False(bindings.RemoveExited());
            var pipeline = new MediaPipeline(null) { Vlc = bindings };
            var engine = pipeline.Engine;
            async Task<Player[]> Sample()
            {
                var frame = await pipeline.SampleAsync(true, "", "", true, false, true,
                    PrivateRules.Default with { SendMedia = false }, () => true, token);
                var list = frame.Listed.Where(p => p.SourcePid != 0).ToArray();
                Assert.All(list, p => Assert.Empty(p.Title));
                Assert.Equal(2, list.Length);
                Assert.All(list, p => Assert.True(p.Toggle));
                return list;
            }
            var initial = await Sample();
            Assert.Equal(mixed ? 1 : 2, initial.Count(p => p.Kind == "video"));
            Assert.Equal(mixed ? 1 : 0, initial.Count(p => p.Kind == "music"));
            Assert.Equal(2, initial.Select(p => p.Name).Distinct().Count());
            var ids = initial.Select(p => p.Id).ToArray();
            Assert.NotEqual(ids[0], ids[1]);
            await initial[0].ToggleAsync(token);
            var single = await Sample();
            Assert.False(single.Single(p => p.Id == ids[0]).Playing);
            Assert.True(single.Single(p => p.Id == ids[1]).Playing);
            await single.Single(p => p.Id == ids[0]).ToggleAsync(token);
            Assert.All(await Sample(), p => Assert.True(p.Playing));
            await engine.ExecuteAsync(ids, false, () => true, token);
            Assert.All(await Sample(), p => Assert.True(engine.CanResume(p)));
            await engine.ExecuteAsync(ids, true, () => true, token);
            Assert.All(await Sample(), p => Assert.True(p.Playing));
            if (!mixed) return;

            // A local pause is outside the group resume set.
            var video = endpoints[0];
            var musicPlayer = endpoints[1];
            await video.Source.ReadAsync(VlcOperation.Pause, () => true, token);
            Assert.False((await Sample()).Single(p => p.Kind == "video").Playing);
            await engine.ExecuteAsync(ids, false, () => true, token);
            var paused = await Sample();
            Assert.All(paused, p => Assert.False(p.Playing));
            Assert.False(engine.CanResume(paused.Single(p => p.Kind == "video")));
            await engine.ExecuteAsync(ids, true, () => true, token);
            var resumed = await Sample();
            Assert.False(resumed.Single(p => p.Kind == "video").Playing);
            Assert.True(resumed.Single(p => p.Kind == "music").Playing);

            // Previously issued capabilities expire when a control grant is revoked.
            var old = resumed.Single(p => p.Kind == "music");
            bindings.Set(musicPlayer.Port, musicPlayer.Source, false, "Read only");
            Assert.False(await old.SetPlaying!(false, token));
            var readOnly = await bindings.SampleAsync(false, () => true, token);
            var song = readOnly.Single(p => p.Kind == "music");
            Assert.False(song.Toggle);
            Assert.True(song.Playing);
            Assert.Null(song.SetPlaying);
            children[0].Kill();
            await children[0].WaitForExitAsync(token);
            Assert.True(bindings.RemoveExited());
            Assert.False(bindings.RemoveExited());
            Assert.Equal(musicPlayer.Port, Assert.Single(bindings.Instances).Key);
            var remaining = Assert.Single(await bindings.SampleAsync(false, () => true, token));
            Assert.Equal(song.Id, remaining.Id);
            Assert.True(remaining.Playing);
        }
        finally
        {
            foreach (var child in children)
            {
                if (!child.HasExited) child.Kill();
                child.WaitForExit(3000);
                child.Dispose();
            }
        }
    }
}
#endif
