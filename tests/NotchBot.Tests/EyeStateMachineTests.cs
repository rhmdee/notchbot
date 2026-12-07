using NotchBot.Core.Eyes;

namespace NotchBot.Tests;

public sealed class EyeStateMachineTests
{
    [Fact]
    public void PriorityOrder_DizzyOverridesAlertOverridesThinkingOverridesHappyOverridesListening()
    {
        var sm = new EyeStateMachine(randomSeed: 42);
        sm.SetMediaState(true, "#A78BFA");
        Assert.Equal(EyeExpression.Listening, sm.Tick(0.016, 0).Expression);

        sm.TriggerHappy(2.5);
        Assert.Equal(EyeExpression.Happy, sm.Tick(0.016, 0).Expression);

        sm.SetAgentState("thinking");
        var thinking = sm.Tick(0.016, 0);
        Assert.Equal(EyeExpression.Thinking, thinking.Expression);
        Assert.Equal(EyePalette.ThinkingCyan, thinking.AccentHex);

        sm.SetAgentState("waiting_approval");
        var alert = sm.Tick(0.016, 0);
        Assert.Equal(EyeExpression.Alert, alert.Expression);
        Assert.Equal(EyePalette.AlertAmber, alert.AccentHex);

        sm.SetHighSystemLoad(true);
        var dizzy = sm.Tick(0.016, 0);
        Assert.Equal(EyeExpression.Dizzy, dizzy.Expression);
        Assert.Equal(EyePalette.DizzyCoral, dizzy.AccentHex);
    }

    [Fact]
    public void SleepyActivatesAfterFiveMinutesIdleAndStopsAnimationFrames()
    {
        var sm = new EyeStateMachine(randomSeed: 42);
        var state = sm.Tick(0.016, userIdleSeconds: 305.0);
        Assert.Equal(EyeExpression.Sleepy, state.Expression);
        Assert.False(state.NeedsAnimationFrame);
    }

    [Fact]
    public void DwellHover_ExpandsOnlyWhenSlowInsidePillFor250ms()
    {
        var sm = new EyeStateMachine(randomSeed: 42);
        // Fast pass inside pill should NOT expand
        sm.UpdateCursor(0, 0, true, 0.05);
        sm.UpdateCursor(50, 0, true, 0.05); // 1000 px/s
        Assert.False(sm.ShouldDwellExpand);

        // Steady dwell inside pill for 0.30s (< 30 px/s) SHOULD expand
        for (int i = 0; i < 6; i++)
        {
            sm.UpdateCursor(50, 0, true, 0.05);
        }
        Assert.True(sm.ShouldDwellExpand);
    }

    [Fact]
    public void PettingGesture_TriggersHappyAndSuppressesDwellExpand()
    {
        var sm = new EyeStateMachine(randomSeed: 42);
        double[] xs = { -20, 20, -20, 20, -20, 20 };
        foreach (var x in xs)
        {
            sm.UpdateCursor(x, 0, isInsidePill: true, dtSeconds: 0.08);
        }

        Assert.False(sm.ShouldDwellExpand);
        Assert.Equal(EyeExpression.Happy, sm.Tick(0.016, 0).Expression);
    }

    [Fact]
    public void CirclingGesture_TriggersDizzyAndSuppressesDwellExpand()
    {
        var sm = new EyeStateMachine(randomSeed: 42);
        for (int i = 0; i <= 24; i++)
        {
            var angle = (i / 24.0) * Math.PI * 2 * 1.4; // > 420 deg
            var x = Math.Cos(angle) * 40.0;
            var y = Math.Sin(angle) * 40.0;
            sm.UpdateCursor(x, y, isInsidePill: true, dtSeconds: 0.04);
        }

        Assert.False(sm.ShouldDwellExpand);
        Assert.Equal(EyeExpression.Dizzy, sm.Tick(0.016, 0).Expression);
    }
}
