namespace NotchBot.Core.Modules;

public sealed record SystemMetricsSnapshot(
    double CpuPercent,
    double RamUsedGb,
    double RamTotalGb,
    double RamPercent,
    int BatteryPercent,
    bool IsPluggedIn,
    double NetDownKbPerSec,
    double NetUpKbPerSec);

public sealed class HighLoadDetector
{
    private readonly double _thresholdPercent;
    private readonly double _sustainSeconds;
    private double _elapsedHighSeconds;

    public HighLoadDetector(double thresholdPercent = 85.0, double sustainSeconds = 10.0)
    {
        _thresholdPercent = thresholdPercent;
        _sustainSeconds = sustainSeconds;
    }

    public bool Update(double cpuPercent, double ramPercent, double dtSeconds)
    {
        if (cpuPercent > _thresholdPercent || ramPercent > _thresholdPercent)
        {
            _elapsedHighSeconds += Math.Max(0, dtSeconds);
        }
        else
        {
            _elapsedHighSeconds = 0.0;
        }

        return _elapsedHighSeconds > _sustainSeconds;
    }
}
