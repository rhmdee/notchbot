namespace NotchBot.Core.Modules;

public sealed class TimerService
{
    private double _remainingSeconds;
    private double _totalSeconds = 25 * 60;

    public bool IsRunning { get; private set; }
    public TimeSpan Remaining => TimeSpan.FromSeconds(Math.Max(0, _remainingSeconds));
    public TimeSpan Total => TimeSpan.FromSeconds(_totalSeconds);
    public double Progress => _totalSeconds > 0 ? Math.Clamp(1.0 - (_remainingSeconds / _totalSeconds), 0.0, 1.0) : 0.0;

    public event Action? Completed;

    public TimerService()
    {
        _remainingSeconds = _totalSeconds;
    }

    public void Start(TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero) return;
        _totalSeconds = duration.TotalSeconds;
        _remainingSeconds = _totalSeconds;
        IsRunning = true;
    }

    public void TogglePause()
    {
        if (_remainingSeconds <= 0)
        {
            _remainingSeconds = _totalSeconds;
        }
        IsRunning = !IsRunning;
    }

    public void Pause() => IsRunning = false;

    public void Reset()
    {
        IsRunning = false;
        _remainingSeconds = _totalSeconds;
    }

    public void Tick(double dtSeconds)
    {
        if (!IsRunning || dtSeconds <= 0) return;

        _remainingSeconds -= dtSeconds;
        if (_remainingSeconds <= 0)
        {
            _remainingSeconds = 0;
            IsRunning = false;
            Completed?.Invoke();
        }
    }

    public string FormatCompact()
    {
        var t = Remaining;
        return t.TotalHours >= 1
            ? $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}"
            : $"{t.Minutes:00}:{t.Seconds:00}";
    }
}
