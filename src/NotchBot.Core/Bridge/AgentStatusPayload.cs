using System.Text.Json.Serialization;

namespace NotchBot.Core.Bridge;

public sealed record TargetWindowHint(
    [property: JsonPropertyName("pid")] int? Pid = null,
    [property: JsonPropertyName("hwnd")] long? Hwnd = null,
    [property: JsonPropertyName("processName")] string? ProcessName = null,
    [property: JsonPropertyName("windowTitleContains")] string? WindowTitleContains = null);

public sealed record AgentStatusPayload(
    [property: JsonPropertyName("agentId")] string AgentId,
    [property: JsonPropertyName("agentName")] string AgentName,
    [property: JsonPropertyName("state")] string State,
    [property: JsonPropertyName("message")] string? Message = null,
    [property: JsonPropertyName("ttlSeconds")] int TtlSeconds = 120,
    [property: JsonPropertyName("targetWindow")] TargetWindowHint? TargetWindow = null);

public sealed record AgentSnapshot(
    string AgentId,
    string AgentName,
    string State,
    string? Message,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ExpiresAt,
    TargetWindowHint? TargetWindow);

public static class AgentStates
{
    public static readonly HashSet<string> Valid = new(StringComparer.OrdinalIgnoreCase)
    {
        "idle", "thinking", "waiting_approval", "done", "error"
    };

    public static int Priority(string state) => state.ToLowerInvariant() switch
    {
        "error" => 5,
        "waiting_approval" => 4,
        "thinking" => 3,
        "done" => 2,
        _ => 1
    };
}
