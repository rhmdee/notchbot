using NotchBot.Core.Config;
using NotchBot.Core.Eyes;

namespace NotchBot.Tests;

public sealed class SpringAndConfigTests
{
    [Fact]
    public void SpringValue_ConvergesToTargetAndSettles()
    {
        var spring = new SpringValue(0.0);
        spring.Target = 100.0;
        for (int i = 0; i < 120; i++)
        {
            spring.Step(1.0 / 60.0);
        }

        Assert.InRange(spring.Value, 99.5, 100.5);
        Assert.True(spring.IsSettled);
    }

    [Fact]
    public void AppConfigStore_ReturnsDefaultsWhenMissingAndRoundTrips()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"notchbot-{Guid.NewGuid()}.json");
        try
        {
            var def = AppConfigStore.Load(tmp);
            Assert.Equal(27182, def.Port);

            def.Port = 28000;
            def.RunAtStartup = true;
            AppConfigStore.Save(tmp, def);

            var loaded = AppConfigStore.Load(tmp);
            Assert.Equal(28000, loaded.Port);
            Assert.True(loaded.RunAtStartup);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }
}
