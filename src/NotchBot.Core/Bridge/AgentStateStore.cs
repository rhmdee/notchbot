namespace NotchBot.Core.Bridge;

public sealed class AgentStateStore
{
    private readonly object _lock = new();
    private readonly Dictionary<string, AgentSnapshot> _agents = new(StringComparer.OrdinalIgnoreCase);

    public void Upsert(AgentStatusPayload payload, DateTimeOffset now)
    {
        var normalizedState = payload.State.Trim().ToLowerInvariant();
        DateTimeOffset? expiresAt = normalizedState is "thinking" or "waiting_approval"
            ? now.AddSeconds(Math.Clamp(payload.TtlSeconds <= 0 ? 120 : payload.TtlSeconds, 5, 3600))
            : null;

        var snapshot = new AgentSnapshot(
            payload.AgentId.Trim(),
            string.IsNullOrWhiteSpace(payload.AgentName) ? payload.AgentId.Trim() : payload.AgentName.Trim(),
            normalizedState,
            payload.Message,
            now,
            expiresAt,
            payload.TargetWindow);

        lock (_lock)
        {
            _agents[snapshot.AgentId] = snapshot;
        }
    }

    public void Dismiss(string agentId)
    {
        lock (_lock)
        {
            if (_agents.TryGetValue(agentId, out var existing))
            {
                _agents[agentId] = existing with
                {
                    State = "idle",
                    ExpiresAt = null
                };
            }
        }
    }

    public bool ExpireStale(DateTimeOffset now)
    {
        bool changed = false;
        lock (_lock)
        {
            foreach (var key in _agents.Keys.ToList())
            {
                var item = _agents[key];
                if (item.ExpiresAt.HasValue && now >= item.ExpiresAt.Value && item.State != "idle")
                {
                    _agents[key] = item with { State = "idle", ExpiresAt = null };
                    changed = true;
                }
            }
        }
        return changed;
    }

    public AgentSnapshot? GetPrimaryActive()
    {
        lock (_lock)
        {
            if (_agents.Count == 0) return null;
            return _agents.Values
                .OrderByDescending(a => AgentStates.Priority(a.State))
                .ThenByDescending(a => a.UpdatedAt)
                .FirstOrDefault();
        }
    }

    public IReadOnlyList<AgentSnapshot> GetAll()
    {
        lock (_lock)
        {
            return _agents.Values
                .OrderByDescending(a => AgentStates.Priority(a.State))
                .ThenByDescending(a => a.UpdatedAt)
                .ToList();
        }
    }
}
