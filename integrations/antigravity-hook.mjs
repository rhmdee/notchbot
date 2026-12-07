#!/usr/bin/env node
// Antigravity global lifecycle hook -> NotchBot (http://127.0.0.1:27182/api/v1/status)
// Automatically turns NotchBot eyes into Thinking (cyan dots) on PreInvocation and Happy (smile) on Stop.

const PORT = Number(process.env.NOTCHBOT_PORT || 27182);
const ENDPOINT = `http://127.0.0.1:${PORT}/api/v1/status`;

let raw = "";
process.stdin.setEncoding("utf8");
process.stdin.on("data", (chunk) => { raw += chunk; });
process.stdin.on("end", async () => {
  try {
    const input = raw.trim() ? JSON.parse(raw) : {};
    const event = input.hookEventName || "";
    let state = "idle";
    let message = "";

    if (event === "PreInvocation") {
      state = "thinking";
      const prompt = String(input.lastUserInput || "").replace(/\s+/g, " ").trim();
      message = prompt ? (prompt.length > 72 ? prompt.slice(0, 69) + "..." : prompt) : "Thinking...";
    } else if (event === "Stop") {
      state = "done";
      message = "Response ready";
    } else {
      process.stdout.write("{}\n");
      return;
    }

    const payload = {
      agentId: "antigravity",
      agentName: "Antigravity",
      state,
      message,
      ttlSeconds: 120,
      targetWindow: { processName: "Antigravity" }
    };

    await fetch(ENDPOINT, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(payload),
      signal: AbortSignal.timeout(500)
    });
  } catch {
    // Never block Antigravity if NotchBot is closed
  } finally {
    process.stdout.write("{}\n");
  }
});
