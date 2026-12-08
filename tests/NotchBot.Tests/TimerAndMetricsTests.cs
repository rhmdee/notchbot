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
    public void HighLoadDetector_Triggers4sBurstThenEntersCooldown()
    {
        var det = new HighLoadDetector(cpuThresholdPercent: 90.0, ramThresholdPercent: 96.0, sustainSeconds: 10.0, burstSeconds: 4.0, cooldownSeconds: 300.0);

        Assert.False(det.Update(95, 50, 5.0));
        Assert.False(det.Update(40, 50, 1.0)); // reset
        Assert.False(det.Update(95, 50, 8.0));
        Assert.True(det.Update(95, 50, 3.0));  // 11s > 10s -> enters 4s burst
        Assert.True(det.Update(95, 50, 2.0));  // still in burst (2s left)
        Assert.False(det.Update(95, 50, 3.0)); // burst ended -> enters 300s cooldown
        Assert.False(det.Update(99, 99, 60.0)); // suppressed during cooldown
    }
}
