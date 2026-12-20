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
    public async Task TwoLocalInstances()
    {
        var movie = Environment.GetEnvironmentVariable("UMBRAL_VLC_FIXTURE");
        Assert.SkipUnless(movie != null && Path.GetFileName(movie) == "UmbralBridge-Video.mp4" && File.Exists(movie),
            "Requires opt-in synthetic VLC fixture");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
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
                var info = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    "VideoLAN", "VLC", "vlc.exe")) {
                    UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
                    ArgumentList = { "--ignore-config", "--no-one-instance", "--no-media-library", "--no-metadata-network-access",
                        "--intf=dummy", "--extraintf=http", "--http-host=127.0.0.1", $"--http-port={port}",
                        $"--http-password={password}", "--no-audio", "--vout=dummy", movie }
                };
                var proc = Process.Start(info)!;
                children.Add(proc);
                var source = new VlcTransport(port, password);
                bindings.Set(port, source, true);
                VlcTrack? track = null;
                for (int attempt = 0; attempt < 30 && track?.State != "playing"; attempt++)
                {
                    await Task.Delay(200, token);
                    Assert.False(proc.HasExited, "VLC exited during setup");
                    try { track = await source.ReadAsync(VlcOperation.Observe, () => true, token); }
                    catch (HttpRequestException) when (attempt < 29) { }
                }
                Assert.Equal(proc.Id, source.Pid);
                Assert.Equal("playing", track?.State);
                Assert.Equal("video", track?.Kind);
            }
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
