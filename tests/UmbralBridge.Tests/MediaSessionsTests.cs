using UmbralBridge.Companion.PrivateAccess;

namespace UmbralBridge.Companion.Tests;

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
        tracker.UpdateDecoders(players, target, "player", _ => false, _ => "Clip", true);
        Assert.Empty(players);
        tracker.UpdateDecoders(players, target, "player", detector.IsDecoding, _ => "Clip", true);
        var id = Assert.Single(players).Id;
        players.Clear();
        tracker.UpdateDecoders(players, target, "player", _ => false, _ => "Clip", true);
        Assert.Equal(id, Assert.Single(players).Id);
        Assert.False(players[0].Playing);
        tracker.Clear();
        players.Clear();
        tracker.UpdateDecoders(players, target, "player", _ => false, _ => "Clip", true);
        Assert.Empty(players);
    }

    [Fact]
    public void PausedVideoSurvivesFocusChangesWithoutRedirectingCommandsOrSharingAnotherWindow()
    {
        var tracker = new MediaSessions();
        var target = new VideoControl((IntPtr)42, 23);
        var song = new Player("song", "music", "music", false, true);
        Player[] Sample(bool focus, bool playing, bool share, string? title = "Episode - Player")
        {
            List<Player> players = [song with { Foreground = !focus }];
            tracker.UpdateDecoders(players, focus ? target : default, focus ? "Player" : "other",
                _ => playing, _ => title, share);
            return tracker.Rank(players);
        }
        var id = Sample(true, true, true)[0].Id;
        var background = Sample(false, false, true);
        Assert.Equal(2, background.Length);
        Assert.Equal("song", background[0].Id);
        Assert.Equal(id, background[1].Id);
        Assert.Equal("Episode", background[1].Title);
        Assert.Null(MediaSessions.Command(background, id));
        var restored = Sample(true, false, false);
        Assert.Equal(id, restored[0].Id);
        Assert.Empty(restored[0].Title);
        Assert.True(restored[0].Toggle);
        Assert.Equal("paused", restored[0].State);
        Assert.Single(Sample(false, false, true, "Different content"));
        Assert.Single(Sample(true, false, true));
        Assert.NotEqual(id, Sample(true, true, true)[0].Id);
        Assert.Single(Sample(false, false, true, null));
    }

    [Theory]
    [InlineData("Resolute.foobar2000modern_cg7j1awqsza28!App", "foobar2000")]
    [InlineData("vlc.exe", "VLC")]
    [InlineData("Other.App.exe", "Other.App")]
    public void DisplayNames(string source, string expected) => Assert.Equal(expected, MediaSessions.Label(source));

    [Fact]
    public void BackgroundVideoRetainsItsOwnCaptionAndNativeSessionTakesOver()
    {
        var tracker = new MediaSessions();
        var target = new VideoControl((IntPtr)42, 23);
        List<Player> players = [];
        tracker.UpdateDecoders(players, target, "player", _ => true, _ => "Clip - Player", true);
        var id = Assert.Single(players).Id;
        players.Clear();
        tracker.UpdateDecoders(players, default, "browser", _ => true, _ => "Clip - Player", true);
        Assert.Equal(id, Assert.Single(players).Id);
        Assert.Equal("Clip", players[0].Title);
        Assert.True(players[0].Playing);
        Assert.False(players[0].Toggle);
        players.Clear();
        players.Add(new("native", "Player", "video", true, true));
        tracker.UpdateDecoders(players, target, "player", _ => true, _ => "Clip - Player", true);
        Assert.Equal("native", Assert.Single(players).Id);
        Assert.False(tracker.HasDecoders);
    }

    [Fact]
    public void StripOnlyPlayerSuffix()
    {
        Assert.Equal("Show - 02", MediaSessions.ContentTitle("Show - 02 - Reproductor multimedia VLC", "VLC"));
        Assert.Equal("Show - 02", MediaSessions.ContentTitle("Show - 02", "VLC"));
    }
}
