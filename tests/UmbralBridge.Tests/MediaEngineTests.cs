using UmbralBridge.Companion.PrivateAccess;

namespace UmbralBridge.Companion.Tests;

public class MediaEngineTests
{
    private sealed class Provider(params Player[] entries) : IMediaProvider
    {
        public bool? Collect(string foreground, List<Player> players)
        {
            players.AddRange(entries);
            return entries.Any(p => p.Playing);
        }
        public void Clear() { }
    }

    private readonly List<string> _calls = [];
    private Player Source(string id, bool playing = true, bool accepts = true) =>
        new(id, id.StartsWith("f", StringComparison.Ordinal) ? "foobar2000" : "VLC",
            id.StartsWith("f", StringComparison.Ordinal) ? "music" : "video", playing, true)
        {
            SetPlaying = (play, _) =>
            {
                _calls.Add(id + (play ? "+" : "-"));
                return Task.FromResult(accepts);
            }
        };

    [Fact]
    public async Task FourVideosAndMusicResumeOnlyConfirmedGroupMembers()
    {
        var engine = new MediaEngine(new Provider(Source("1"), Source("2"), Source("3", false),
            Source("4", accepts:false)), new Provider(Source("foobar")));
        var list = engine.Collect("vlc", out var playing).ToArray();
        Assert.True(playing);
        Assert.Equal(5, list.Length);
        engine.Observe(list);
        var ids = list.Select(p => p.Id).ToArray();
        await engine.ExecuteAsync(ids, false, () => true, TestContext.Current.CancellationToken);
        Assert.Equal(new[] {"1-", "2-", "4-", "foobar-"}, _calls);
        engine.Observe([Source("foobar", false), Source("3", false), Source("2"), Source("1", false), Source("4", false)]);
        await engine.ExecuteAsync(ids, true, () => true, TestContext.Current.CancellationToken);
        Assert.Equal(new[] {"1-", "2-", "4-", "foobar-", "1+", "foobar+"}, _calls);
        await engine.ExecuteAsync(ids, true, () => true, TestContext.Current.CancellationToken);
        Assert.Equal(6, _calls.Count);
    }

    [Fact]
    public async Task LockDisappearanceAndManualResumeInvalidateGroup()
    {
        foreach (var reason in new[] {"lock", "closed", "resumed"})
        {
            var engine = new MediaEngine();
            engine.Observe([Source("1")]);
            await engine.ExecuteAsync(["1"], false, () => true, TestContext.Current.CancellationToken);
            engine.Observe([Source("1", false)]);
            Assert.True(engine.CanResume(Source("1", false)));
            if (reason == "lock") engine.Clear();
            else if (reason == "closed") engine.Observe([]);
            else engine.Observe([Source("1")]);
            engine.Observe([Source("1", false)]);
            await engine.ExecuteAsync(["1"], true, () => true, TestContext.Current.CancellationToken);
            Assert.DoesNotContain("1+", _calls);
        }
    }

    [Fact]
    public void SustainedAudioIsReadOnlyAndDoesNotDuplicateExistingSessions()
    {
        var audio = new AudioPlayers(new AudioPlayback());
        List<Player> players = [Source("one")];
        Assert.True(audio.Merge([(42, 1, "vlc"), (43, 1, "foobar2000"), (44, 1, "other")], players));
        Assert.Equal(2, players.Count);
        var song = players[1];
        Assert.False(song.Toggle);
        Assert.Equal("music", song.Kind);
        Assert.Empty(song.Title);
        players.Clear();
        audio.Merge([(43, 2, "foobar2000")], players);
        Assert.NotEqual(song.Id, Assert.Single(players).Id);
    }

    [Fact]
    public async Task OneCancelledPlayerDoesNotLoseAcknowledgedPauses()
    {
        var engine = new MediaEngine();
        var unresponsive = Source("slow") with { SetPlaying = (_, _) => throw new OperationCanceledException() };
        engine.Observe([Source("fast"), unresponsive]);
        await engine.ExecuteAsync(["fast", "slow"], false, () => true, TestContext.Current.CancellationToken);
        engine.Observe([Source("fast", false), Source("slow", false)]);
        Assert.True(engine.CanResume(Source("fast", false)));
        Assert.False(engine.CanResume(Source("slow", false)));
    }

    [Fact]
    public async Task NeverRedirectOrToggleAmbiguousSources()
    {
        var engine = new MediaEngine(new Provider(Source("a")), new Provider(Source("a")));
        Assert.Empty(engine.Collect("", out _));
        engine.Observe([Source("b"), Source("c") with { SetPlaying = null }]);
        await engine.ExecuteAsync(["a","c"], false, () => true, TestContext.Current.CancellationToken);
        await engine.ExecuteAsync(["b","b"], false, () => true, TestContext.Current.CancellationToken);
        await engine.ExecuteAsync(["b"], false, () => false, TestContext.Current.CancellationToken);
        Assert.Empty(_calls);
    }
}
