using System.Text.Json;

namespace NotchBot.Core.Config;

public sealed class AppConfig
{
    public int Port { get; set; } = 27182;
    public int MonitorIndex { get; set; } = 0;
    public bool RunAtStartup { get; set; } = false;
    public bool EnableCursorFollow { get; set; } = true;
    public bool EnableHighLoadDizzy { get; set; } = true;
    public int HighLoadCpuThreshold { get; set; } = 90;
    public int HighLoadRamThreshold { get; set; } = 96;
    public bool ShowIdleClockAndBattery { get; set; } = true;
    public string CliPromptCommand { get; set; } = "claude -p \"{prompt}\"";
    public string AccentColorHex { get; set; } = "#F8FAFC";
}

public static class AppConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NotchBot",
        "config.json");

    public static AppConfig Load(string? path = null)
    {
        var target = path ?? DefaultPath;
        if (!File.Exists(target))
        {
            return new AppConfig();
        }

        try
        {
            var json = File.ReadAllText(target);
            return JsonSerializer.Deserialize<AppConfig>(json, JsonOptions) ?? new AppConfig();
        }
        catch
        {
            return new AppConfig();
        }
    }

    public static void Save(string? path, AppConfig config)
    {
        var target = path ?? DefaultPath;
        var dir = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var json = JsonSerializer.Serialize(config, JsonOptions);
        File.WriteAllText(target, json);
    }
}
