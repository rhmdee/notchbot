using NotchBot.Core.Modules;

namespace NotchBot.Tests;

public sealed class TimerAndMetricsTests
{
    [Fact]
    public void TimerService_CountsDownAndFiresCompletedOnce()
    {
        var timer = new TimerService();
        int completedCount = 0;
        timer.Completed += () => completedCount++;

        timer.Start(TimeSpan.FromSeconds(10));
        timer.Tick(6.0);
        Assert.True(timer.IsRunning);
        Assert.Equal("00:04", timer.FormatCompact());

        timer.Pause();
        timer.Tick(10.0);
        Assert.Equal("00:04", timer.FormatCompact());

        timer.TogglePause();
        timer.Tick(5.0);
        Assert.False(timer.IsRunning);
        Assert.Equal(1, completedCount);
    }

    [Fact]
    public void HighLoadDetector_IgnoresBriefSpikesAndTriggersAfter10Seconds()
    {
        var det = new HighLoadDetector(thresholdPercent: 85.0, sustainSeconds: 10.0);

        Assert.False(det.Update(92, 50, 5.0));
        Assert.False(det.Update(40, 50, 1.0)); // reset
        Assert.False(det.Update(90, 50, 8.0));
        Assert.True(det.Update(90, 50, 3.0));  // 11s > 10s
    }
}
