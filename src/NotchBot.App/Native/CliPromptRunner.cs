using System.Diagnostics;
using NotchBot.Core.Bridge;
using NotchBot.Core.Config;

namespace NotchBot.App.Native;

public sealed class CliPromptRunner
{
    private readonly LocalBridgeServer _bridge;
    private readonly AgentStateStore _agentStore;
    private readonly Func<AppConfig> _getConfig;
    public event Action? StateChanged;

    public CliPromptRunner(LocalBridgeServer bridge, AgentStateStore agentStore, Func<AppConfig> getConfig)
    {
        _bridge = bridge;
        _agentStore = agentStore;
        _getConfig = getConfig;
    }

    public async Task DispatchAsync(string prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt)) return;

        // 1. Prefer live WebSocket agent if connected
        if (_bridge.HasConnectedWebSocketClient)
        {
            var sent = await _bridge.SendUserPromptAsync(prompt);
            if (sent) return;
        }

        // 2. Hybrid fallback: spawn user-configured CLI command
        var template = _getConfig().CliPromptCommand;
        if (string.IsNullOrWhiteSpace(template)) return;

        var escaped = prompt.Replace("\"", "\\\"");
        var fullCmd = template.Replace("{prompt}", escaped);

        _agentStore.Upsert(new AgentStatusPayload("cli-fallback", "CLI Agent", "thinking", prompt, 180), DateTimeOffset.UtcNow);
        StateChanged?.Invoke();

        _ = Task.Run(async () =>
        {
            try
            {
                var psi = new ProcessStartInfo("cmd.exe", $"/c {fullCmd}")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using var proc = Process.Start(psi);
                if (proc is not null)
                {
                    await proc.WaitForExitAsync();
                    var state = proc.ExitCode == 0 ? "done" : "error";
                    var msg = proc.ExitCode == 0 ? "CLI prompt finished" : $"CLI exited ({proc.ExitCode})";
                    _agentStore.Upsert(new AgentStatusPayload("cli-fallback", "CLI Agent", state, msg), DateTimeOffset.UtcNow);
                    StateChanged?.Invoke();
                }
            }
            catch (Exception ex)
            {
                _agentStore.Upsert(new AgentStatusPayload("cli-fallback", "CLI Agent", "error", ex.Message), DateTimeOffset.UtcNow);
                StateChanged?.Invoke();
            }
        });
    }
}
