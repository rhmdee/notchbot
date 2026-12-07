<#
.SYNOPSIS
  Zero-dependency hook script to report AI agent status to NotchBot (127.0.0.1:27182).
.EXAMPLE
  pwsh -File notch-notify.ps1 -State thinking -AgentName "Claude Code" -Message "Running tests..."
#>
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet("idle", "thinking", "waiting_approval", "done", "error")]
    [string]$State,

    [string]$AgentId = "cli-agent",
    [string]$AgentName = "AI Agent",
    [string]$Message = "",
    [string]$ProcessName = "",
    [int]$TtlSeconds = 120,
    [int]$Port = 27182
)

$body = @{
    agentId = $AgentId
    agentName = $AgentName
    state = $State
    message = $Message
    ttlSeconds = $TtlSeconds
}

if (-not [string]::IsNullOrWhiteSpace($ProcessName)) {
    $body.targetWindow = @{ processName = $ProcessName }
}

try {
    $json = $body | ConvertTo-Json -Compress -Depth 3
    Invoke-RestMethod -Uri "http://127.0.0.1:$Port/api/v1/status" -Method Post -ContentType "application/json" -Body $json -TimeoutSec 1 | Out-Null
}
catch {
    # Silently ignore when NotchBot is not running so hooks never block an agent
}
