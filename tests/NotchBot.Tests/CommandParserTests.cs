using NotchBot.Core.Modules;

namespace NotchBot.Tests;

public sealed class CommandParserTests
{
    private static readonly AppShortcut[] SampleApps =
    {
        new("Visual Studio Code", @"C:\Apps\Code.lnk"),
        new("Figma", @"C:\Apps\Figma.lnk"),
        new("Windows Terminal", @"C:\Apps\wt.lnk")
    };

    [Fact]
    public void ParsesAgentPromptSystemControlsTimerAndApps()
    {
        var prompt = Assert.Single(CommandParser.Parse("> fix build", SampleApps));
        Assert.Equal("fix build", Assert.IsType<AgentPromptCommand>(prompt).Prompt);

        var vol = Assert.Single(CommandParser.Parse("vol 50", SampleApps));
        var sysVol = Assert.IsType<SystemControlCommand>(vol);
        Assert.Equal("Volume", sysVol.Action);
        Assert.Equal(50, sysVol.Value);

        var pomo = Assert.Single(CommandParser.Parse("pomo", SampleApps));
        Assert.Equal(TimeSpan.FromMinutes(25), Assert.IsType<TimerCommand>(pomo).Duration);

        var timer = Assert.Single(CommandParser.Parse("timer 10m", SampleApps));
        Assert.Equal(TimeSpan.FromMinutes(10), Assert.IsType<TimerCommand>(timer).Duration);

        var app = Assert.IsType<LaunchAppCommand>(CommandParser.Parse("code", SampleApps)[0]);
        Assert.Equal("Visual Studio Code", app.Shortcut.Name);
    }

    [Fact]
    public void SafeMathEvaluator_ComputesValidArithmeticAndRejectsInjection()
    {
        var calc1 = Assert.Single(CommandParser.Parse("= 1280 * 1.5", SampleApps));
        var m1 = Assert.IsType<MathResultCommand>(calc1);
        Assert.Equal(1920.0, m1.Result, precision: 6);
        Assert.Equal("1,920", m1.Formatted);

        var calc2 = Assert.Single(CommandParser.Parse("(10 + 5) / 3", SampleApps));
        Assert.Equal(5.0, Assert.IsType<MathResultCommand>(calc2).Result, precision: 6);

        // Review Focus #5: Injection / malformed input returns empty without throwing
        Assert.Empty(CommandParser.Parse("= 1; calc.exe", SampleApps));
        Assert.Empty(CommandParser.Parse("= 10 / 0", SampleApps));
    }
}
