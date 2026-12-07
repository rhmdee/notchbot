#!/usr/bin/env node
// Minimal zero-dependency MCP stdio server exposing `report_status` for NotchBot.
import readline from "node:readline";

const PORT = Number(process.env.NOTCHBOT_PORT || 27182);
const ENDPOINT = `http://127.0.0.1:${PORT}/api/v1/status`;

const TOOLS = [
  {
    name: "report_status",
    description: "Update NotchBot desktop robot eyes and status card.",
    inputSchema: {
      type: "object",
      properties: {
        state: {
          type: "string",
          enum: ["idle", "thinking", "waiting_approval", "done", "error"],
          description: "Current AI agent state"
        },
        message: { type: "string", description: "Short status message for the notch" },
        agentName: { type: "string", description: "Display name (default: Antigravity)" },
        processName: { type: "string", description: "Optional process name for Focus App" }
      },
      required: ["state"]
    }
  }
];

function send(msg) {
  process.stdout.write(JSON.stringify(msg) + "\n");
}

async function handleRequest(req) {
  if (req.method === "initialize") {
    return send({
      jsonrpc: "2.0",
      id: req.id,
      result: {
        protocolVersion: "2024-11-05",
        capabilities: { tools: {} },
        serverInfo: { name: "mcp-notch-bridge", version: "0.1.0" }
      }
    });
  }

  if (req.method === "tools/list") {
    return send({ jsonrpc: "2.0", id: req.id, result: { tools: TOOLS } });
  }

  if (req.method === "tools/call" && req.params?.name === "report_status") {
    const args = req.params.arguments || {};
    const payload = {
      agentId: "mcp-agent",
      agentName: args.agentName || "Antigravity",
      state: args.state || "idle",
      message: args.message || "",
      ttlSeconds: 120,
      ...(args.processName ? { targetWindow: { processName: args.processName } } : {})
    };

    let text = "Updated NotchBot status.";
    try {
      const res = await fetch(ENDPOINT, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(payload),
        signal: AbortSignal.timeout(1000)
      });
      if (!res.ok) text = `NotchBot returned HTTP ${res.status}.`;
    } catch {
      text = "NotchBot is not currently running on localhost.";
    }

    return send({
      jsonrpc: "2.0",
      id: req.id,
      result: { content: [{ type: "text", text }] }
    });
  }

  if (req.id !== undefined) {
    send({
      jsonrpc: "2.0",
      id: req.id,
      error: { code: -32601, message: `Method not found: ${req.method}` }
    });
  }
}

const rl = readline.createInterface({ input: process.stdin, crlfDelay: Infinity });
rl.on("line", (line) => {
  const trimmed = line.trim();
  if (!trimmed) return;
  try {
    const req = JSON.parse(trimmed);
    handleRequest(req);
  } catch {
    // ignore malformed lines
  }
});
