using UmbralBridge.Companion.PrivateAccess;
using UmbralBridge.Companion.SystemStatus;

namespace UmbralBridge.Companion.Tests;

public class PcActivityTests
{
    [Fact]
    public void SessionEndKeepsOnlyRecentRequestsAndIgnoresCancelledEvents()
    {
        using var monitor = new SessionEndMonitor();
        var now = DateTime.UtcNow;
        Assert.Equal("unknown", monitor.Recent(now));
        monitor.Observe(now, "Apagar");
        Assert.Equal("shutdown", monitor.Recent(now.AddSeconds(2)));
        monitor.Cancel(now.AddSeconds(3));
        monitor.Observe(now.AddSeconds(1), "Apagar");
        Assert.Equal("unknown", monitor.Recent(now.AddSeconds(4)));
        monitor.Observe(now.AddSeconds(5), "Reinicio");
        monitor.Observe(now.AddSeconds(4), "Apagar");
        Assert.Equal("restart", monitor.Recent(now.AddSeconds(6)));
        Assert.Equal("unknown", monitor.Recent(now.AddSeconds(36)));
    }

    [Theory]
    [InlineData("Apagar", "shutdown")]
    [InlineData("power off", "shutdown")]
    [InlineData("Reinicio", "restart")]
    [InlineData("restart", "restart")]
    [InlineData("sign out", "unknown")]
    [InlineData(null, "unknown")]
    public void OnlyKnownSystemEndReasonsAreReported(string? kind, string expected) =>
        Assert.Equal(expected, PowerSignals.ClassifyEnd(kind));

    [Fact]
    public void MusicPreferenceChangesIdleButNotPlaybackOrRules()
    {
        var pc = new PcActivity();
        var rules = new PrivateRules(false, false, [new(), new(), new(), new(RuleKind.Playing)]);
        var included = PlaybackState.Resolve(true, "music", false, false, true);
        Assert.Equal("playing", pc.Classify(false, 360, included, 0));
        var excluded = PlaybackState.Resolve(true, "music", false, false, false);
        Assert.Equal(new PlaybackState(true, "music", false), excluded);
        Assert.Equal("active", pc.Classify(false, 20, excluded, 2000));
        Assert.Equal("idle", pc.Classify(false, 360, excluded, 4000));
        var result = rules.Report(true, "", "", "Stormcrow", excluded.Playing);
        Assert.True(result.Rules["rule_4"]);
        Assert.Empty(result.Media);
        Assert.Empty(rules.Report(false, "", "", "", excluded.Playing).Rules);
    }

    [Fact]
    public void VideoTakesPriorityOverExcludedMusicAndPauseKeepsKnownType()
    {
        var video = new PlaybackState(true, "video", true);
        Assert.Equal(video, PlaybackState.Resolve(true, "music", true, false, false));
        Assert.Equal(video, PlaybackState.Resolve(true, "video", false, false, false));
        Assert.Equal(new PlaybackState(false, "video", false), PlaybackState.Resolve(false, "video", false, false, true));
        Assert.Equal(new PlaybackState(null, "unknown", null), PlaybackState.Resolve(null, null, false, false, true));
        Assert.Equal(new PlaybackState(true, "unknown", false), PlaybackState.Resolve(false, null, false, true, false));
        Assert.Equal(new PlaybackState(true, "unknown", true), PlaybackState.Resolve(false, "music", false, true, true));
    }

    [Fact]
    public void PausedSessionCannotStealForegroundVideoCommands()
    {
        var paused = new Player("paused", "music", "music", false, true);
        var video = new Player("foreground", "video", "video", true, true, Foreground: true);
        var sessions = new MediaSessions();
        Assert.Same(video, MediaSessions.Primary(sessions.Rank([paused, video]), true, true));
        Assert.Null(MediaSessions.Primary([paused], true, true));
        Assert.Null(MediaSessions.Primary([paused], true, false));
        Assert.Same(paused, MediaSessions.Primary([paused], false, false));
    }

    [Fact]
    public void VideoToggleRequiresTheExactDecoderProcessAndAWindow()
    {
        var target = new VideoControl((IntPtr)5, 123);
        Assert.False(target.Matches(new() { ["pid_1234_engine"] = 99 }));
        Assert.False(target.Matches(new() { ["pid_123_engine"] = 0 }));
        Assert.True(target.Matches(new() { ["pid_123_engine"] = 99 }));
        Assert.False(new VideoControl(IntPtr.Zero, 123).Matches(new() { ["pid_123_engine"] = 99 }));
        Assert.False(default(VideoControl).Toggle());
    }

    [Fact]
    public void SilentVideoSurvivesLongIdleAndPausingKeepsTheGracePeriod()
    {
        var video = new VideoPlayback();
        var pc = new PcActivity();
        string State(long time, long ticks) => pc.Classify(false, 7200,
            false | video.Sample(new() { ["decoder"] = ticks }, time), time);
        Assert.Equal("unknown", State(0, 10));
        Assert.Equal("unknown", State(2000, 20));
        Assert.Equal("playing", State(4000, 30));
        Assert.Equal("grace", State(6000, 30));
        for (long time = 8000; time < 124000; time += 2000)
            Assert.Equal("grace", State(time, 30));
        Assert.Equal("idle", State(124000, 30));
    }

    [Fact]
    public void UnrelatedDecodersAndCounterResetsDoNotProvePlayback()
    {
        var video = new VideoPlayback();
        Assert.False(video.Sample(null, 0));
        Assert.Null(video.Sample(new() { ["a"] = 100, ["b"] = 20 }, 2000));
        Assert.Null(video.Sample(new() { ["a"] = 120, ["b"] = 20 }, 4000));
        Assert.Null(video.Sample(new() { ["a"] = 120, ["b"] = 30 }, 6000));
        Assert.False(video.Sample(new() { ["b"] = 10 }, 8000));
        video.Reset();
        Assert.Null(video.Sample(new() { ["b"] = 40 }, 10000));
        Assert.Null(video.Sample(new() { ["b"] = 50 }, 12000));
        Assert.Null(video.Sample(new() { ["b"] = 60 }, 24000));
        Assert.False(video.Sample(new(), 26000));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Losing_one_output_does_not_reset_another_players_activity(bool failedFirst)
    {
        var audio = new AudioPlayback();
        Assert.Null(audio.Sample([42], 0));
        var sources = AudioPlayback.CollectSources(new[] { failedFirst, !failedFirst }, (failed, ids) =>
        {
            if (failed) throw new InvalidOperationException("Endpoint disconnected");
            ids.Add(42);
        });
        Assert.True(audio.Sample(sources, 4000));
        Assert.Equal(42, Assert.Single(audio.Sustained));
    }

    [Fact]
    public void Incomplete_audio_scan_is_not_silence()
    {
        Assert.Null(AudioPlayback.CollectSources(new[] { 1, 2 }, (id, _) =>
        {
            if (id == 2) throw new InvalidOperationException("Endpoint disconnected");
        }));
        Assert.Empty(AudioPlayback.CollectSources(new[] { 1 }, (_, _) => { })!);
    }

    [Fact]
    public void AudioFallbackRequiresSustainedSignalFromOneSource()
    {
        var audio = new AudioPlayback();
        Assert.Null(audio.Sample([1], 0));
        Assert.Null(audio.Sample([2], 2000));
        Assert.Null(audio.Sample([2, 3], 4000));
        Assert.True(audio.Sample([2], 6000));
        Assert.False(audio.Sample([], 8000));
        Assert.Null(audio.Sample([2], 10000));
        Assert.Null(audio.Sample([2], 20000));
        Assert.Null(audio.Sample(null, 21000));
        Assert.Null(audio.Sample([2], 25000));
    }

    [Fact]
    public void MovieOutlastsIdleAndSurvivesShortPause()
    {
        var activity = new PcActivity();
        Assert.Equal("playing", activity.Classify(false, 7200, true, 0));
        Assert.Equal("grace", activity.Classify(false, 7319, false, 119999));
        Assert.Equal("idle", activity.Classify(false, 7320, false, 120000));
    }

    [Theory]
    [InlineData(true, true, true, "locked")]
    [InlineData(null, true, true, "unknown")]
    [InlineData(false, null, false, "unknown")]
    [InlineData(false, false, true, "held")]
    [InlineData(false, false, false, "idle")]
    public void LongIdle(bool? locked, bool? playing, bool hold, string expected) =>
        Assert.Equal(expected, new PcActivity().Classify(locked, 7200, playing, 0, hold));

    [Fact]
    public void InputTimerWraps()
    {
        Assert.Equal(2, SystemMetricsService.IdleSeconds(4294968296L, uint.MaxValue - 999));
        Assert.Equal("active", new PcActivity().Classify(false, 299, false, 0));
    }
}
