namespace NotchBot.Core.Eyes;

public sealed class EyeStateMachine
{
    private readonly SpringValue _lookX = new(0.0, stiffness: 220, damping: 24);
    private readonly SpringValue _lookY = new(0.0, stiffness: 220, damping: 24);
    private readonly Random _rng;

    private string _agentState = "idle";
    private bool _isMediaPlaying;
    private string? _albumAccentHex;
    private bool _isTimerAlert;
    private bool _isHighSystemLoad;

    private double _happyRemaining;
    private double _gestureDizzyRemaining;
    private double _errorDizzyRemaining;

    // Blink scheduler
    private double _nextBlinkIn;
    private double _blinkElapsed = -1.0;
    private bool _pendingDoubleBlink;
    private const double BlinkDuration = 0.14;

    // Dwell & Gesture tracking
    private double _dwellInsideSeconds;
    private double _lastCursorDx;
    private double _lastCursorDy;
    private bool _hasLastCursor;
    private double _cursorSpeedPxPerSec;

    private readonly Queue<(double Time, double Dx, double Dy, bool Inside)> _cursorSamples = new();
    private double _clockSeconds;
    private double _phaseSeconds;

    public bool EnableCursorFollow { get; set; } = true;
    public string IdleAccentHex { get; set; } = EyePalette.IdleWhite;

    /// <summary>
    /// True ONLY when cursor dwells inside the pill for >= 250ms at low velocity (&lt; 30 px/s)
    /// and no playful petting/circling gesture is currently active.
    /// </summary>
    public bool ShouldDwellExpand { get; private set; }

    public EyeStateMachine(int? randomSeed = null)
    {
        _rng = randomSeed.HasValue ? new Random(randomSeed.Value) : new Random();
        _nextBlinkIn = NextBlinkInterval();
    }

    public void SetAgentState(string state)
    {
        var normalized = (state ?? "idle").Trim().ToLowerInvariant();
        if (normalized == "done" && _agentState != "done")
        {
            TriggerHappy(2.5);
        }
        else if (normalized == "error" && _agentState != "error")
        {
            _errorDizzyRemaining = 4.0;
        }

        _agentState = normalized;
    }

    public void SetMediaState(bool isPlaying, string? albumAccentHex)
    {
        _isMediaPlaying = isPlaying;
        _albumAccentHex = string.IsNullOrWhiteSpace(albumAccentHex) ? null : albumAccentHex;
    }

    public void SetTimerAlert(bool active) => _isTimerAlert = active;

    public void SetHighSystemLoad(bool highLoad) => _isHighSystemLoad = highLoad;

    public void TriggerHappy(double durationSeconds = 2.5)
    {
        _happyRemaining = Math.Max(_happyRemaining, durationSeconds);
    }

    public void ResetDwell()
    {
        _dwellInsideSeconds = 0.0;
        ShouldDwellExpand = false;
    }

    public void UpdateCursor(double dxFromPillCenter, double dyFromPillCenter, bool isInsidePill, double dtSeconds)
    {
        if (dtSeconds <= 0.0)
        {
            dtSeconds = 1.0 / 60.0;
        }

        _clockSeconds += dtSeconds;

        if (_hasLastCursor)
        {
            var vx = (dxFromPillCenter - _lastCursorDx) / dtSeconds;
            var vy = (dyFromPillCenter - _lastCursorDy) / dtSeconds;
            _cursorSpeedPxPerSec = Math.Sqrt(vx * vx + vy * vy);
        }
        else
        {
            _cursorSpeedPxPerSec = 0.0;
            _hasLastCursor = true;
        }

        _lastCursorDx = dxFromPillCenter;
        _lastCursorDy = dyFromPillCenter;

        // Eye tracking target clamped to crisp eye-box bounds (+/- 5px X, +/- 2.5px Y)
        if (EnableCursorFollow)
        {
            _lookX.Target = Math.Clamp(dxFromPillCenter / 80.0, -1.0, 1.0) * 5.0;
            _lookY.Target = Math.Clamp(dyFromPillCenter / 80.0, -1.0, 1.0) * 2.5;
        }
        else
        {
            _lookX.Target = 0.0;
            _lookY.Target = 0.0;
        }

        // Maintain rolling 1.2s sample window for petting & circling gestures
        _cursorSamples.Enqueue((_clockSeconds, dxFromPillCenter, dyFromPillCenter, isInsidePill));
        while (_cursorSamples.Count > 0 && _clockSeconds - _cursorSamples.Peek().Time > 1.2)
        {
            _cursorSamples.Dequeue();
        }

        var gestureDetected = DetectGestures();

        // Dwell-expand gate: inside pill >= 0.25s AND slow (< 30 px/s) AND no playful gesture active
        if (isInsidePill && _cursorSpeedPxPerSec < 30.0 && !gestureDetected && _gestureDizzyRemaining <= 0.0)
        {
            _dwellInsideSeconds += dtSeconds;
            ShouldDwellExpand = _dwellInsideSeconds >= 0.25;
        }
        else
        {
            _dwellInsideSeconds = 0.0;
            ShouldDwellExpand = false;
        }
    }

    public EyeRenderState Tick(double dtSeconds, double userIdleSeconds)
    {
        var dt = Math.Clamp(dtSeconds, 0.0, 0.05);
        _phaseSeconds += dt;

        if (_happyRemaining > 0.0) _happyRemaining = Math.Max(0.0, _happyRemaining - dt);
        if (_gestureDizzyRemaining > 0.0) _gestureDizzyRemaining = Math.Max(0.0, _gestureDizzyRemaining - dt);
        if (_errorDizzyRemaining > 0.0) _errorDizzyRemaining = Math.Max(0.0, _errorDizzyRemaining - dt);

        var lx = _lookX.Step(dt);
        var ly = _lookY.Step(dt);

        // Update blink state
        var blinkScaleY = StepBlink(dt);

        // Priority-ordered state resolution:
        // 1. Dizzy > 2. Alert > 3. Thinking > 4. Happy > 5. Listening > 6/7. CursorFollow/Blink > 8. Sleepy
        if (_errorDizzyRemaining > 0.0 || _gestureDizzyRemaining > 0.0 || _isHighSystemLoad)
        {
            return new EyeRenderState(EyeExpression.Dizzy, EyePalette.DizzyCoral, 0, 0, 1.0, _phaseSeconds, true);
        }

        if (_agentState == "waiting_approval" || _isTimerAlert)
        {
            return new EyeRenderState(EyeExpression.Alert, EyePalette.AlertAmber, lx * 0.35, ly * 0.35, 1.0, _phaseSeconds, true);
        }

        if (_agentState == "thinking")
        {
            return new EyeRenderState(EyeExpression.Thinking, EyePalette.ThinkingCyan, 0, 0, 1.0, _phaseSeconds, true);
        }

        if (_happyRemaining > 0.0)
        {
            return new EyeRenderState(EyeExpression.Happy, EyePalette.HappyEmerald, 0, 0, 1.0, _phaseSeconds, true);
        }

        if (_isMediaPlaying)
        {
            var col = _albumAccentHex ?? EyePalette.ListeningFallbackPurple;
            return new EyeRenderState(EyeExpression.Listening, col, lx * 0.4, ly * 0.4, blinkScaleY, _phaseSeconds, true);
        }

        if (userIdleSeconds > 300.0)
        {
            return new EyeRenderState(EyeExpression.Sleepy, EyePalette.SleepySlate, 0, 0, 1.0, _phaseSeconds, false);
        }

        var isBlinking = _blinkElapsed >= 0.0;
        var expr = isBlinking ? EyeExpression.Blink : EyeExpression.CursorFollow;
        var needsFrame = isBlinking || !_lookX.IsSettled || !_lookY.IsSettled;
        return new EyeRenderState(expr, IdleAccentHex, lx, ly, blinkScaleY, _phaseSeconds, needsFrame);
    }

    private double StepBlink(double dt)
    {
        if (_blinkElapsed >= 0.0)
        {
            _blinkElapsed += dt;
            if (_blinkElapsed >= BlinkDuration)
            {
                _blinkElapsed = -1.0;
                if (_pendingDoubleBlink)
                {
                    _pendingDoubleBlink = false;
                    _nextBlinkIn = 0.12;
                }
                else
                {
                    _nextBlinkIn = NextBlinkInterval();
                }

                return 1.0;
            }

            var progress = _blinkElapsed / BlinkDuration; // 0 -> 1
            var closeFactor = Math.Sin(progress * Math.PI); // 0 -> 1 -> 0
            return Math.Max(0.15, 1.0 - 0.85 * closeFactor);
        }

        _nextBlinkIn -= dt;
        if (_nextBlinkIn <= 0.0)
        {
            _blinkElapsed = 0.0;
            _pendingDoubleBlink = _rng.NextDouble() < 0.15;
        }

        return 1.0;
    }

    private double NextBlinkInterval() => 3.0 + _rng.NextDouble() * 3.0;

    private bool DetectGestures()
    {
        if (_cursorSamples.Count < 6)
        {
            return false;
        }

        var samples = _cursorSamples.ToArray();

        // 1. Circling gesture: cumulative angular sweep around pill center >= 420 deg (7.33 rad)
        double totalAngle = 0.0;
        for (int i = 1; i < samples.Length; i++)
        {
            var prev = samples[i - 1];
            var curr = samples[i];
            var r1 = Math.Sqrt(prev.Dx * prev.Dx + prev.Dy * prev.Dy);
            var r2 = Math.Sqrt(curr.Dx * curr.Dx + curr.Dy * curr.Dy);
            if (r1 < 8.0 || r2 < 8.0 || r1 > 220.0 || r2 > 220.0) continue;

            var a1 = Math.Atan2(prev.Dy, prev.Dx);
            var a2 = Math.Atan2(curr.Dy, curr.Dx);
            var diff = a2 - a1;
            while (diff > Math.PI) diff -= 2 * Math.PI;
            while (diff < -Math.PI) diff += 2 * Math.PI;
            totalAngle += diff;
        }

        if (Math.Abs(totalAngle) >= 7.33)
        {
            _gestureDizzyRemaining = 3.0;
            _cursorSamples.Clear();
            return true;
        }

        // 2. Petting gesture: >= 3 horizontal direction reversals inside the pill within 0.8s
        int reversals = 0;
        int lastSign = 0;
        double cutoff = _clockSeconds - 0.8;
        for (int i = 1; i < samples.Length; i++)
        {
            if (samples[i].Time < cutoff || !samples[i].Inside || !samples[i - 1].Inside) continue;
            var dx = samples[i].Dx - samples[i - 1].Dx;
            if (Math.Abs(dx) < 3.0) continue;
            var sign = dx > 0 ? 1 : -1;
            if (lastSign != 0 && sign != lastSign)
            {
                reversals++;
            }
            lastSign = sign;
        }

        if (reversals >= 3)
        {
            TriggerHappy(2.5);
            _cursorSamples.Clear();
            return true;
        }

        return false;
    }
}
