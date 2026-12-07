# NotchBot — Windows Expressive Robot Notch Design Spec

**Date:** 2026-12-07  
**Status:** Ready for Approval  
**Working Name:** NotchBot *(renameable anytime)*  
**Target Platform:** Windows 10 (1903+) / Windows 11 (x64)

---

## 1. Intent & Why

Create a lightweight, high-resolution Windows desktop notch (inspired by Apple's Dynamic Island and expressive desktop robots like Anki Vector / EMO) that sits flush at the top edge of the screen.

Its core personality is a pair of **pure-vector OLED robot eyes** that react in real time to AI coding agents (thinking, waiting for approval, done, error), cursor movement, media playback, and system load—while expanding on demand into a clean, modular productivity hub without bloating RAM or getting in the way of browser tabs and fullscreen apps.

---

## 2. Goals, Non-Goals & Anti-Goals

### Goals
- **Expressive, crisp robot eyes:** Pure vector rendering (zero bitmap sprites) that stays razor-sharp across 1080p, 1440p, and 4K monitors at 100%–250% Windows DPI scaling.
- **Ultra-lightweight footprint:** Stay under **45 MB RAM** (Private Working Set) and **< 1% CPU** when idle, with animations pausing automatically when static or hidden.
- **Universal AI Agent companion:** Work with Antigravity, Claude Code, Cursor, Codex, and custom agents via a simple loopback HTTP/WebSocket API + lightweight hook/MCP adapters.
- **Rich yet uncluttered utility hub:** Support 7 daily-driver modules (AI Agent Status, Media/SMTC, File Shelf, Timer/Pomodoro, System Monitor, Clipboard/Quick Notes, Command Palette) organized into tabs so the expanded notch stays clean and fast.
- **Frictionless Windows ergonomics:** Auto-hide during fullscreen games/videos, debounced hover expand, direct drag-and-drop onto the collapsed notch, and `Alt+Space` command bar.

### Non-Goals
- Full multi-turn AI chat client with markdown rendering and long conversation history inside the notch (Command Palette only sends short prompts/commands).
- Cloud sync, user accounts, or telemetry servers (100% local-first).
- Cross-platform macOS/Linux support (Windows-native APIs are an intentional strength here).

### Anti-Goals (What would count as failure)
- **RAM bloat:** Shipping Chromium/WebView2 or Electron and idling at 100–250 MB RAM.
- **Blurry/pixelated eyes:** Using raster PNG/GIF sprite sheets that break on HiDPI screens.
- **Accidental tab-blocking annoyance:** Instantly expanding every time the mouse grazes a Chrome tab, or staying visible over fullscreen YouTube/games.
- **Kitchen-sink clutter:** Cramming all 7 widgets simultaneously into one giant expanded panel.

---

## 3. Technical Constraints & Performance Budgets

| Metric | Target | Enforcement Mechanism |
|---|---|---|
| Idle RAM (Private Working Set) | **≤ 50 MB target (70 MB hard ceiling)** *(Builder/Architect call)* | Native .NET 8 WPF, Workstation GC (`ServerGarbageCollection=false`), raw Win32 P/Invoke (`Shell_NotifyIcon`, `GetSystemTimes`, `GetIfTable2` — no WinForms/`PerformanceCounter`), no heavy third-party UI kits, lazy tab instantiation, capped in-memory clipboard thumbnail cache |
| Idle CPU | **< 1%** | Frame loop (`CompositionTarget.Rendering`) only runs during active animations or cursor movement; stops completely when sleeping or hidden |
| Animation Smoothness | **60–120 FPS** | DirectX hardware-accelerated WPF vector `PathGeometry` + time-delta spring physics |
| DPI & Sharpness | **Per-Monitor DPI v2** | All eyes, icons, and notch chrome drawn with vector paths and device-independent pixels |
| Local API Security | **Loopback only** | Bind strictly to `127.0.0.1` (default port `27182`, configurable) |

---

## 4. Approaches Considered & Selected

| Approach | Idle RAM | High-Res Vector | Windows Native APIs (SMTC, OLE DnD, Clipboard) | Verdict |
|---|---|---|---|---|
| **1. C# (.NET 8) + WPF (DirectX Vector) + Win32/WinRT** | ~25–45 MB | Native GPU `PathGeometry` + Per-Monitor DPI v2 | First-class & mature; `.NET 8.0.428` already installed on target machine | **Selected** — best balance of low RAM, sharp vector graphics, native Windows integration, and fast iteration for 7 UI modules |
| **2. Pure Rust + Win32 + Direct2D / Skia** | ~8–20 MB | Native Direct2D/Skia | High engineering effort for bidirectional OLE Drag-and-Drop, IME text input, and 7 interactive UI tabs from scratch; Rust not yet installed | Rejected — disproportionate UI complexity for 7 rich modules |
| **3. Tauri v2 (Rust + WebView2)** | ~70–140 MB (WebView2 Chromium processes) | SVG/Canvas | Requires native workarounds for dragging files *out* of WebView to external apps | Rejected — violates low-RAM goal |
| **4. Electron** | ~150–300 MB | SVG/Canvas | Heavy runtime | Dropped immediately |

---

## 5. Physical Notch Behavior & Window Architecture

### Window Properties
- **Topmost Overlay:** Borderless transparent WPF window (`AllowsTransparency=True`, `WindowStyle=None`, `Topmost=True`, `ShowInTaskbar=False`).
- **Hidden from Alt+Tab:** Apply `WS_EX_TOOLWINDOW` via Win32 `SetWindowLongPtr`.
- **Positioning:** Anchored flush to top-center of the primary monitor by default (with monitor selector in Settings).
- **Shape & Surface:** Pure OLED black `#000000` fill, flat top edge flush with screen bezel, smooth concave "ears" + rounded bottom corners (`CornerRadius` ~16px idle, ~22px expanded) and a subtle 1px `#1F2937` / `rgba(255,255,255,0.08)` hairline rim when expanded so it remains legible over dark apps.

### Notch Lifecycle States
1. **`Hidden` (Fullscreen Auto-Hide):**
   - Polls fullscreen state lightly (every 1s or via `SetWinEventHook` foreground change) using `SHQueryUserNotificationState` (`QUNS_BUSY`, `QUNS_RUNNING_D3D_FULL_SCREEN`) + foreground window bounds matching monitor bounds (excluding Explorer desktop/shell).
   - Smoothly slides up off-screen and suspends the render loop.
2. **`IdleCompact` (~170px × 32px):**
   - Displays the expressive robot eyes centered in the pill.
   - Optional micro side-indicators when relevant (e.g., tiny album equalizer pulse on right when music plays, tiny countdown text when timer runs, subtle status dot when agent is active).
3. **`PeekNotification` (~260px × 36px, auto-collapses after 3s):**
   - Briefly widens to show a one-line status toast (e.g., *"Agent done"*, *"Approval needed"*, track title change, or *"File added to shelf"*) alongside the matching eye expression.
4. **`Expanded` (~540px × 230px):**
   - Triggered by: **dwell-hovering** over the idle pill for **250ms** with low cursor velocity (`< 30 px/s`, *architect call* — prevents accidental expansion when moving toward browser tabs AND lets playful petting/circling gestures work uninterrupted without popping open the panel), clicking the pill, or dragging a file onto the pill.
   - Collapses when mouse leaves for **400ms** (unless pinned, actively typing in Notes/Command Bar, or dragging), clicking outside, or pressing `Escape`.
   - Top row inside Expanded view retains a mini version of the robot eyes on the left + clean icon tab bar + pin/settings controls on the right.
5. **`CommandPalette` (~540px × 64px–280px dynamic):**
   - Triggered globally via **`Alt+Space`** (configurable). Automatically activates window focus into the search/command input; closes on `Escape` or after executing a command.
6. **`DragDropTarget` (Instant Shelf Auto-Open):**
   - When the user drags a file/image onto the collapsed notch, it skips the 250ms hover delay and immediately expands directly into the **File Shelf** drop zone.

### System Tray & Startup *(Sensible Defaults — adjustable by user)*
- System Tray (`NotifyIcon`) with right-click menu: *Toggle Visibility*, *Pin/Unpin*, *Select Monitor*, *Settings*, *Run at Startup*, *Quit*.
- Single-instance enforcement via named `Mutex`.

---

## 6. Robot Eyes Engine (Visual Style & Expression State Machine)

### Art Direction
- **Style:** OLED Vector Minimalis (inspired by Anki Vector & EMO) — clean geometric rounded rectangles / capsules and smooth Bezier curves rendered in pure vector on `#000000`.
- **Adaptive Accent Palette:**
  - `Idle / Blink / CursorFollow`: Crisp White `#F8FAFC` (or Soft Cyan `#38BDF8` accent option)
  - `Thinking` (Agent busy): Electric Cyan `#38BDF8`
  - `Alert / NeedsApproval / TimerDone`: Warm Amber `#F59E0B`
  - `Happy / Smile / Done`: Emerald `#34D399`
  - `Dizzy / Error / HighLoad`: Coral Red `#FB7185`
  - `Listening / Music`: Clamped dominant color from current SMTC album art (high-luminance clamped so it never looks muddy on `#000000`)

### Priority-Ordered Expression State Machine
Higher-priority states override lower ones; transitions use smooth spring interpolation so shapes morph naturally rather than snapping.

| Priority | Expression | Visual Vector Form | Triggers |
|---|---|---|---|
| 1 (Highest) | **Dizzy (`Puyeng`)** | Two rotating Archimedean spirals (obat nyamuk) in `#FB7185` | (a) Agent reports `error` (lasts 4s or until acknowledged), (b) CPU or RAM > 85% sustained for > 10s, (c) Playful trigger: user circles cursor rapidly around/over the notch |
| 2 | **Alert (`NeedsApproval`)** | Wide bright amber eyes + subtle angled brow / pulsing `!` indicator | AI agent reports `waiting_approval`, or Quick Timer / Pomodoro finishes |
| 3 | **Thinking (`Mikir`)** | Eyes morph into 3 rhythmic bouncing dots (`• • •`) in `#38BDF8` | Connected AI agent reports `thinking` / `working` / `tool_running` |
| 4 | **Happy (`Senyum`)** | Two smooth upward-curved arcs (`⌒ ⌒`) in `#34D399` | Lasts ~2.5s when agent reports `done`, file dropped into Shelf, timer started, or user "pets" the notch (gentle horizontal hover back-and-forth) |
| 5 | **Listening (`Musik`)** | Slightly relaxed/content eyes with subtle rhythmic bounce + mini 3-bar equalizer beside eyes | Windows SMTC reports active audio playback |
| 6 | **CursorFollow (`Ngikutin Kursor`)** | Normal capsule eyes smoothly offset toward global cursor coordinates (`GetCursorPos`), clamped within safe eye-box bounds | Active whenever cursor moves (polling throttled/stopped when cursor is stationary) |
| 7 | **Blink (`Kedip`)** | Smooth vertical squash-and-stretch blink (120ms) overlaid on idle/cursor-follow eyes | Randomized every 3–6 seconds, with ~15% chance of natural double-blink |
| 8 (Lowest) | **Sleepy (`Ngantuk`)** | Half-closed eyelids + slow gentle breathing fade + tiny vector `z` | No keyboard/mouse input (`GetLastInputInfo`) for > 5 minutes and no active agent/music |

---

## 7. Modular Features (7 Modules via Clean Tab Architecture)

To prevent visual clutter and keep memory/CPU low, the Expanded view uses **5 clean tabs** plus the dedicated **Command Palette (`Alt+Space`)**. Inactive tabs do not run high-frequency timers or heavy bindings.

1. **Overview Tab (AI Agent Status + Media / Now Playing)**
   - **AI Agent Panel:** Shows connected agent(s), current state badge, latest status message/step, elapsed time, and quick actions (**Focus App** and **Dismiss**). When `waiting_approval` is active, NotchBot strictly acts as a safe notifier + window jumper (clicking **Focus App** brings the IDE/terminal to foreground so the user reviews & approves there; **Dismiss** only clears NotchBot's local alert and never auto-approves). When multiple agents connect, shows the most active one with a compact switcher.
   - **Media / Now Playing Panel (Windows SMTC):** Reads system-wide media via `GlobalSystemMediaTransportControlsSessionManager` (Spotify, YouTube/Chrome, Edge, VLC, etc.). Displays rounded album art thumbnail, track title, artist, and Prev / Play-Pause / Next controls.
2. **File Shelf Tab (Bidirectional Drag & Drop Tray)**
   - Drag files, folders, or images onto the notch to stage them in a horizontal card grid (shows file icon/thumbnail + filename).
   - **Session-only & zero large-file duplication** *(architect call)*: Stores file path references for existing disk files; only writes to `%LOCALAPPDATA%\NotchBot\shelf\` for raw clipboard/pasted images and purges that temp folder cleanly on app exit so stale paths never accumulate across restarts.
   - **Drag Out:** Uses native WPF `DragDrop.DoDragDrop` with `DataFormats.FileDrop` so users can drag items straight into Figma, Discord, Chrome upload dialogs, or Explorer. Supports individual remove and "Clear All".
3. **Clipboard & Quick Notes Tab**
   - **Clipboard History (RAM-Only & Password-Safe)** *(architect call)*: Hooks `AddClipboardFormatListener` (`WM_CLIPBOARDUPDATE`). Stores last 25 text/image entries strictly in RAM (never persisted to plaintext disk to prevent credential leaks) and honors Windows `ExcludeClipboardContentFromMonitorProcessing` / `CanIncludeInClipboardHistory` clipboard formats so password managers (1Password, Bitwarden, etc.) are automatically skipped. Image thumbnails capped at max 5 in RAM. Click any item to copy back to clipboard.
   - **Quick Scratchpad:** Single lightweight plain-text note area auto-saved (debounced 500ms) to `%LOCALAPPDATA%\NotchBot\notes.txt`.
4. **Timer / Pomodoro Tab**
   - One-click presets (`5m`, `15m`, `25m`, custom minutes) + Start/Pause/Reset.
   - While running, displays a compact `MM:SS` indicator on the right edge of the collapsed Idle pill. On completion, triggers `Alert` robot eyes + optional subtle chime.
5. **System Monitor Tab**
   - Displays CPU %, RAM used/total, Battery % & charging status, and Network Up/Down rate.
   - **Power-saving polling rule:** Polls every **1s** only while the System Monitor tab is actively open; drops to **every 8s** in the background (solely to feed the optional high-load `Dizzy` eye trigger).
6. **Command Palette Mode (`Alt+Space`)**
   - Lightweight Raycast-style single input bar with instant fuzzy filtering:
     - **App Launcher:** Indexes Start Menu `.lnk` shortcuts (`%ProgramData%\Microsoft\Windows\Start Menu`, `%APPDATA%\Microsoft\Windows\Start Menu`) once on startup + file watcher.
     - **System Controls:** `vol <0-100>`, `mute`, `bright <0-100>` (WMI/DDC-CI where supported), `lock`, `sleep`.
     - **Quick Timer:** `timer 10m` / `pomo`.
     - **Inline Calculator:** Expressions starting with `=` or valid math (`1280 * 1.5`).
     - **Quick Agent Prompt (Hybrid):** Prefix `> <instruction>` first checks if an interactive agent is connected over the local WebSocket (`user_prompt` event); if none is connected, falls back to spawning a user-configured CLI command template (e.g., `claude -p "{prompt}"` or custom script in `config.json`), updating NotchBot's eyes to `Thinking` while it runs and showing a brief completion toast.

---

## 8. Universal AI Agent Local Bridge Protocol

NotchBot runs a lightweight embedded loopback server on **`127.0.0.1:27182`** (using `System.Net.HttpListener` + WebSocket support—no heavy ASP.NET Core/Kestrel overhead needed, keeping RAM minimal).

### Endpoints
- **`POST /api/v1/status`** — Fire-and-forget status update (ideal for CLI hooks like Claude Code / Cursor / scripts):
  ```json
  {
    "agentId": "antigravity-main",
    "agentName": "Antigravity",
    "state": "thinking",
    "message": "Refactoring eye animation spring physics...",
    "ttlSeconds": 120,
    "targetWindow": {
      "pid": 12345,
      "processName": "Antigravity",
      "windowTitleContains": "NotchBot"
    }
  }
  ```
  - Supported `state` values: `"idle" | "thinking" | "waiting_approval" | "done" | "error"`.
  - If an agent crashes without sending `"idle"`, `ttlSeconds` (default 120s) automatically expires stale `"thinking"` states back to `"idle"`.
  - **Window Focus Mechanism** *(architect call)*: `targetWindow` is optional (`pid`, `hwnd`, `processName`, or `windowTitleContains`). Because NotchBot receives foreground permission when the user clicks **Focus App**, NotchBot executes the Win32 `SetForegroundWindow` switch directly—making Focus App work reliably even for one-shot HTTP hooks and MCP servers. If `targetWindow` is omitted, the *Focus App* button is hidden.
- **`GET /api/v1/health`** — Returns `{ "status": "ok", "version": "0.1.0" }`.
- **`WS /api/v1/ws`** — Persistent bidirectional connection:
  - Agent → NotchBot: `{ "type": "status", ... }`
  - NotchBot → Agent: `{ "type": "user_prompt", "agentId": "...", "text": "..." }` (notification-only for approvals; no remote approve/reject commands).

### Companion Integration Adapters (Included in Repo under `integrations/`)
- **`notch-notify.ps1`:** Zero-dependency PowerShell one-liner script for CLI hooks (Claude Code `PreToolUse` / `Stop` / `Notification`, Codex, Cursor).
- **`mcp-notch-bridge/`:** Minimal lightweight MCP server (Node/Bun) exposing a `report_status` tool so Antigravity or any MCP-compatible agent can update NotchBot's eyes and status directly.

---

## 9. Phased Implementation Roadmap (High-Level)

1. **Phase 1 — Core Shell, Vector Robot Eyes & Agent Bridge:**
   - Top-center OLED WPF window, Win32 `WS_EX_TOOLWINDOW`, fullscreen auto-hide, hover/click expand spring animation, Per-Monitor DPI v2.
   - Pure vector Robot Eyes engine with all 8 expressions + priority state machine + cursor tracking.
   - Loopback HTTP/WS bridge (`127.0.0.1:27182`) + `notch-notify.ps1` + MCP bridge + Overview Agent Status card.
2. **Phase 2 — Media (SMTC) & Bidirectional File Shelf:**
   - Windows SMTC integration + adaptive album accent color + Listening eye expression.
   - File Shelf tab with instant drag-onto-notch auto-expand and native OLE drag-out.
3. **Phase 3 — Timer/Pomodoro, System Monitor & Clipboard/Notes:**
   - Timer with idle pill countdown & Alert eyes.
   - Low-overhead System Monitor + high-load Dizzy trigger.
   - Bounded Clipboard History listener + Quick Scratchpad.
4. **Phase 4 — Command Palette (`Alt+Space`), Settings & RAM Optimization:**
   - Global hotkey, Start Menu app index, calculator, system controls, quick agent prompt dispatch.
   - Settings modal/panel (monitor choice, port, CLI fallback command for `>`, autostart, cursor-follow toggle, high-load dizzy toggle), System Tray menu, and RAM/CPU profiling pass to verify ≤ 50 MB idle target (70 MB ceiling).

---

## 10. Decisions Left to the Builder
- Exact spring physics constants (stiffness, damping, animation curve durations) for eye morphing and notch expand/collapse.
- Exact Bezier geometry control points for each eye expression and spiral math parameters.
- Internal WPF project structure (MVVM toolkit choice, XAML ResourceDictionary layout, DI container if any).
- Exact local config file schema under `%LOCALAPPDATA%\NotchBot\config.json` and unit test framework (e.g., xUnit) for state machine & API protocol tests.
