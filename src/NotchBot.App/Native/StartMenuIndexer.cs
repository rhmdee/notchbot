using System.IO;
using NotchBot.Core.Modules;

namespace NotchBot.App.Native;

public static class StartMenuIndexer
{
    public static IReadOnlyList<AppShortcut> Scan()
    {
        var dirs = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu)
        };

        var seen = new Dictionary<string, AppShortcut>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in dirs)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
            try
            {
                foreach (var file in Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
                {
                    var name = Path.GetFileNameWithoutExtension(file);
                    if (string.IsNullOrWhiteSpace(name) || name.Contains("Uninstall", StringComparison.OrdinalIgnoreCase))
                        continue;
                    seen.TryAdd(name, new AppShortcut(name, file));
                }
            }
            catch { }
        }

        return seen.Values.OrderBy(a => a.Name).ToList();
    }
}
