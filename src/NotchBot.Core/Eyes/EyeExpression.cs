namespace NotchBot.Core.Eyes;

public enum EyeExpression
{
    Dizzy = 1,
    Alert = 2,
    Thinking = 3,
    Happy = 4,
    Listening = 5,
    CursorFollow = 6,
    Blink = 7,
    Sleepy = 8
}

public static class EyePalette
{
    public const string IdleWhite = "#F8FAFC";
    public const string ThinkingCyan = "#38BDF8";
    public const string AlertAmber = "#F59E0B";
    public const string HappyEmerald = "#34D399";
    public const string DizzyCoral = "#FB7185";
    public const string ListeningFallbackPurple = "#A78BFA";
    public const string SleepySlate = "#94A3B8";
}

public sealed record EyeRenderState(
    EyeExpression Expression,
    string AccentHex,
    double LookOffsetX,
    double LookOffsetY,
    double BlinkScaleY,
    double PhaseSeconds,
    bool NeedsAnimationFrame);
