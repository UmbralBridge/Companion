using HASS.Agent.Companion.PrivateAccess;
using HASS.Agent.Companion.SystemStatus;

namespace HASS.Agent.Companion.Tests;

public class PcActivityTests
{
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
