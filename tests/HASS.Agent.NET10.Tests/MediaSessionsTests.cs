using HASS.Agent.Companion.PrivateAccess;

namespace HASS.Agent.Companion.Tests;

public class MediaSessionsTests
{
    [Fact]
    public void ReturnsToMusicAfterShortVideoEvenWithThreePausedSessions()
    {
        var tracker = new MediaSessions();
        var song = new Player("song", "player", "music", true, true);
        var clip = new Player("clip", "browser", "video", true, true);
        var other = song with { Id = "other", Playing = false, Current = true };
        var third = other with { Id = "third", Current = false };
        Assert.Equal(song, tracker.Rank([other, third, song])[0]);
        var paused = song with { Playing = false };
        Assert.Equal(clip, tracker.Rank([other, paused, third, clip])[0]);
        Assert.Equal(paused, tracker.Rank([third, other, paused])[0]);
        Assert.Equal("third", tracker.Rank([other, paused, third with { Foreground = true }])[0].Id);
        tracker.Clear();
        Assert.Equal(other, tracker.Rank([paused, other])[0]);
    }

    [Fact]
    public void RemovedOrDisabledSessionNeverRedirectsToAnotherPlayer()
    {
        var a = new Player("a", "app", "music", false, true);
        var b = a with { Id = "b" };
        Assert.Same(b, MediaSessions.Command([a,b], "b"));
        Assert.Null(MediaSessions.Command([a], "b"));
        Assert.Null(MediaSessions.Command([a,b with { Toggle = false }], "b"));
        Assert.Null(MediaSessions.Command([a,b], null));
    }

    [Fact]
    public void OnlyAnAdvancingForegroundDecoderCanStartAVideoSession()
    {
        var detector = new VideoPlayback();
        var tracker = new MediaSessions();
        var target = new VideoControl((IntPtr)1, 23);
        for (int i=1; i<=3; i++)
            detector.Sample(new() { ["pid_23_video"] = i, ["pid_12_video"] = 12 }, 2000*i);
        Assert.True(detector.IsDecoding(target));
        Assert.False(detector.IsDecoding(new((IntPtr)2, 12)));
        List<Player> players = [];
        tracker.AddDecoder(players, target, false, "player");
        Assert.Empty(players);
        tracker.AddDecoder(players, target, true, "player");
        var id = Assert.Single(players).Id;
        players.Clear();
        tracker.AddDecoder(players, target, false, "player");
        Assert.Equal(id, Assert.Single(players).Id);
        Assert.False(players[0].Playing);
        tracker.Clear();
        players.Clear();
        tracker.AddDecoder(players, target, false, "player");
        Assert.Empty(players);
    }
}
