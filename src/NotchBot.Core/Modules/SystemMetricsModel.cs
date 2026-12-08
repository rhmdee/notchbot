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
    private double _cpuThresholdPercent;
    private double _ramThresholdPercent;
    private readonly double _sustainSeconds;
    private readonly double _burstSeconds;
    private readonly double _cooldownSeconds;

    private double _elapsedHighSeconds;
    private double _burstRemaining;
    private double _cooldownRemaining;

    public HighLoadDetector(
        double cpuThresholdPercent = 90.0,
        double ramThresholdPercent = 96.0,
        double sustainSeconds = 10.0,
        double burstSeconds = 4.0,
        double cooldownSeconds = 300.0)
    {
        _cpuThresholdPercent = cpuThresholdPercent;
        _ramThresholdPercent = ramThresholdPercent;
        _sustainSeconds = sustainSeconds;
        _burstSeconds = burstSeconds;
        _cooldownSeconds = cooldownSeconds;
    }

    public void Configure(double cpuThresholdPercent, double ramThresholdPercent)
    {
        _cpuThresholdPercent = Math.Clamp(cpuThresholdPercent, 50.0, 100.0);
        _ramThresholdPercent = Math.Clamp(ramThresholdPercent, 50.0, 100.0);
        _elapsedHighSeconds = 0.0;
        _burstRemaining = 0.0;
        _cooldownRemaining = 0.0;
    }

    public bool Update(double cpuPercent, double ramPercent, double dtSeconds)
    {
        var dt = Math.Max(0.0, dtSeconds);

        if (_burstRemaining > 0.0)
        {
            _burstRemaining -= dt;
            if (_burstRemaining <= 0.0)
            {
                _burstRemaining = 0.0;
                _cooldownRemaining = _cooldownSeconds;
                return false;
            }
            return true;
        }

        if (_cooldownRemaining > 0.0)
        {
            _cooldownRemaining = Math.Max(0.0, _cooldownRemaining - dt);
            _elapsedHighSeconds = 0.0;
            return false;
        }

        if (cpuPercent > _cpuThresholdPercent || ramPercent > _ramThresholdPercent)
        {
            _elapsedHighSeconds += dt;
            if (_elapsedHighSeconds > _sustainSeconds)
            {
                _elapsedHighSeconds = 0.0;
                _burstRemaining = _burstSeconds;
                return true;
            }
        }
        else
        {
            _elapsedHighSeconds = 0.0;
        }

        return false;
    }
}
