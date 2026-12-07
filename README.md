# NotchBot

A lightweight, high-resolution OLED vector Windows desktop notch (C# / .NET 8 + WPF) with expressive robot eyes, a universal loopback AI Agent bridge, and 7 modular productivity tools.

## Features
- **Pure-Vector OLED Robot Eyes** (DPI-independent, razor-sharp up to 4K): Idle, Cursor Follow, Natural Blink, Happy Smile (`^ ^`), Thinking (`•••` staggered wave), Dizzy (counter-rotating Archimedean spirals), Alert (`!`), Listening (adaptive SMTC album color), and Sleepy (`z`).
- **Concave Top-Ear Silhouette**: Flush to the top edge of your Windows 10/11 screen, auto-hides in fullscreen games/videos, dwell-hover (`250ms` at `< 30 px/s`) so playful petting/circling gestures never accidentally open the panel.
- **5 Modular Tabs + Single-Row Status Tray**:
  - **Overview**: AI Agent status card (*Focus App* / *Dismiss*) + Windows SMTC Now Playing controls.
  - **File Shelf**: Instant drag-onto-notch auto-open + bidirectional OLE drag-out (session-only, no large file duplication).
  - **Clipboard & Quick Notes**: Strictly RAM-only history (skips password managers) + auto-saved scratchpad.
  - **Timer / Pomodoro**: Quick presets (`5m`, `15m`, `25m`) with idle pill countdown.
  - **System Monitor**: Adaptive polling (`1s` when open, `8s` background) + high-load dizzy trigger.
- **Command Palette (`Alt+Space`)**: Fuzzy Start Menu app launcher, safe inline calculator, system controls, quick timer, and hybrid `> <prompt>` agent dispatch.
- **Universal AI Agent Bridge (`http://127.0.0.1:27182`)**: Loopback HTTP + WebSocket API with included `integrations/notch-notify.ps1` hook and zero-dependency `integrations/mcp-notch-bridge/` MCP server.

## Quick Start
```powershell
dotnet test tests/NotchBot.Tests
dotnet run --project src/NotchBot.App -c Release
```

## Trigger Robot Eyes via PowerShell
```powershell
powershell -File integrations/notch-notify.ps1 -State thinking -AgentName "Antigravity" -Message "Building vector eyes..."
powershell -File integrations/notch-notify.ps1 -State done -AgentName "Antigravity" -Message "All tests passed!"
```
