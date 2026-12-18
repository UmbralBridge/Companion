using Windows.Media.Control;
using UmbralBridge.Companion.PrivateAccess;
using UmbralBridge.Companion.SystemStatus;

namespace UmbralBridge.Companion.Tests;

// Explicit desktop test. Only synthetic filenames are matched, nothing is sent to HA.
public class LiveMediaTests(ITestOutputHelper output)
{
    [Fact]
    public async Task LocalPlayers()
    {
        var mode = Environment.GetEnvironmentVariable("UMBRAL_MEDIA_TEST");
        Assert.SkipUnless(mode is "video" or "music" or "both", "Requires local VLC or foobar2000 fixtures");
        var pipeline = new MediaPipeline(await GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        bool video = false, song = false;
        for (int i = 0; i < 16; i++)
        {
            var (title, process) = SystemMetricsService.ReadActiveWindow();
            bool Available() => SystemMetricsService.ReadSessionLocked(strict: true) == false;
            var frame = await pipeline.SampleAsync(Available(), title, process, true, true, true,
                PrivateRules.Default, Available, timeout.Token);
            video = frame.Listed.Any(p => p.Playing && p.Kind == "video" && p.Name == "VLC"
                && p.Title.Contains("UmbralBridge-Video", StringComparison.OrdinalIgnoreCase));
            song = frame.Listed.Any(p => p.Playing && p.Name.Equals("foobar2000", StringComparison.OrdinalIgnoreCase)
                && (p.Title.Contains("UmbralBridge-Audio", StringComparison.OrdinalIgnoreCase)
                    || (p.Native is null && !p.Toggle && p.Kind == "music")));
            if ((mode == "music" || video) && (mode == "video" || song))
            {
                foreach (var p in frame.Listed.Where(p => p.Name is "VLC" or "foobar2000"))
                    output.WriteLine($"{p.Name} native={p.Native is not null} individual={p.Toggle} group={p.SetPlaying is not null}");
                if (Environment.GetEnvironmentVariable("UMBRAL_TEST_CONTROL") == "1")
                {
                    var targets = frame.Listed.Where(p => p.Playing && p.SetPlaying is not null &&
                        ((mode != "video" && p.Name == "foobar2000" && p.Title == "UmbralBridge-Audio.mp3") ||
                         (mode != "music" && p.Name == "VLC" && p.Title == "UmbralBridge-Video.mp4")))
                        .Select(p => p.Id).ToArray();
                    Assert.SkipWhen(targets.Length == 0, "Neither fixture exposes explicit Windows controls");
                    foreach (var resume in new[] { false, true })
                    {
                        await pipeline.Engine.ExecuteAsync(targets, resume, Available, timeout.Token);
                        await Task.Delay(1500, timeout.Token);
                        var next = await pipeline.SampleAsync(Available(), title, process, true, true, true,
                            PrivateRules.Default, Available, timeout.Token);
                        foreach (var id in targets)
                            Assert.Contains(next.Listed, p => p.Id == id && p.Playing == resume);
                        if (video && !targets.Contains(frame.Listed.First(p => p.Name == "VLC").Id))
                            Assert.Contains(next.Listed, p => p.Name == "VLC" && p.Playing);
                    }
                }
                return;
            }
            await Task.Delay(1500, timeout.Token);
        }
        Assert.Fail($"Expected {mode}. Detected VLC={video}, foobar2000={song}");
    }
}
