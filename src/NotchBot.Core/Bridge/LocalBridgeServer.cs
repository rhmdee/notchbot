using System.Collections.Concurrent;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace NotchBot.Core.Bridge;

public sealed class LocalBridgeServer : IDisposable
{
    private const int MaxPayloadBytes = 65536;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private HttpListener? _listener;
    private CancellationTokenSource? _cts;
    private readonly ConcurrentDictionary<Guid, WebSocket> _wsClients = new();

    public event Action<AgentStatusPayload>? StatusReceived;
    public bool IsRunning => _listener is { IsListening: true };
    public bool HasConnectedWebSocketClient => _wsClients.Values.Any(ws => ws.State == WebSocketState.Open);

    public Task<(bool Started, string? Error)> StartAsync(int port)
    {
        Stop();

        var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");

        try
        {
            listener.Start();
        }
        catch (Exception ex)
        {
            try { listener.Close(); } catch { }
            return Task.FromResult<(bool, string?)>((false, ex.Message));
        }

        _listener = listener;
        _cts = new CancellationTokenSource();
        _ = Task.Run(() => AcceptLoopAsync(listener, _cts.Token));
        return Task.FromResult<(bool, string?)>((true, null));
    }

    public async Task<bool> SendUserPromptAsync(string prompt, string? agentId = null)
    {
        var openClients = _wsClients.Values.Where(ws => ws.State == WebSocketState.Open).ToList();
        if (openClients.Count == 0) return false;

        var payload = JsonSerializer.Serialize(new
        {
            type = "user_prompt",
            agentId,
            text = prompt
        });
        var bytes = Encoding.UTF8.GetBytes(payload);
        var segment = new ArraySegment<byte>(bytes);

        bool sentAny = false;
        foreach (var ws in openClients)
        {
            try
            {
                await ws.SendAsync(segment, WebSocketMessageType.Text, true, CancellationToken.None);
                sentAny = true;
            }
            catch
            {
                // Ignore broken client sockets; cleanup happens in WS loop
            }
        }
        return sentAny;
    }

    private async Task AcceptLoopAsync(HttpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && listener.IsListening)
        {
            HttpListenerContext ctx;
            try
            {
                ctx = await listener.GetContextAsync();
            }
            catch
            {
                break;
            }

            _ = Task.Run(() => HandleContextAsync(ctx, ct), ct);
        }
    }

    private async Task HandleContextAsync(HttpListenerContext ctx, CancellationToken ct)
    {
        try
        {
            var path = ctx.Request.Url?.AbsolutePath?.TrimEnd('/') ?? "";
            var method = ctx.Request.HttpMethod.ToUpperInvariant();

            if (path.Equals("/api/v1/health", StringComparison.OrdinalIgnoreCase) && method == "GET")
            {
                await WriteJsonAsync(ctx.Response, 200, "{\"status\":\"ok\",\"version\":\"0.1.0\"}");
                return;
            }

            if (path.Equals("/api/v1/ws", StringComparison.OrdinalIgnoreCase) && ctx.Request.IsWebSocketRequest)
            {
                await HandleWebSocketAsync(ctx, ct);
                return;
            }

            if (path.Equals("/api/v1/status", StringComparison.OrdinalIgnoreCase) && method == "POST")
            {
                await HandleStatusPostAsync(ctx);
                return;
            }

            await WriteJsonAsync(ctx.Response, 404, "{\"error\":\"not_found\"}");
        }
        catch
        {
            try { await WriteJsonAsync(ctx.Response, 500, "{\"error\":\"internal_error\"}"); } catch { }
        }
    }

    private async Task HandleStatusPostAsync(HttpListenerContext ctx)
    {
        if (ctx.Request.ContentLength64 > MaxPayloadBytes)
        {
            await WriteJsonAsync(ctx.Response, 413, "{\"error\":\"payload_too_large\"}");
            return;
        }

        using var ms = new MemoryStream();
        var buffer = new byte[4096];
        int total = 0;
        int read;
        while ((read = await ctx.Request.InputStream.ReadAsync(buffer)) > 0)
        {
            total += read;
            if (total > MaxPayloadBytes)
            {
                await WriteJsonAsync(ctx.Response, 413, "{\"error\":\"payload_too_large\"}");
                return;
            }
            ms.Write(buffer, 0, read);
        }

        var body = Encoding.UTF8.GetString(ms.ToArray());
        if (!TryParseStatusPayload(body, out var payload))
        {
            await WriteJsonAsync(ctx.Response, 400, "{\"error\":\"invalid_payload\"}");
            return;
        }

        StatusReceived?.Invoke(payload!);
        await WriteJsonAsync(ctx.Response, 200, "{\"ok\":true}");
    }

    private async Task HandleWebSocketAsync(HttpListenerContext ctx, CancellationToken ct)
    {
        var wsContext = await ctx.AcceptWebSocketAsync(null);
        var ws = wsContext.WebSocket;
        var id = Guid.NewGuid();
        _wsClients[id] = ws;

        var buffer = new byte[8192];
        try
        {
            while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                using var ms = new MemoryStream();
                WebSocketReceiveResult result;
                do
                {
                    result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", ct);
                        return;
                    }
                    ms.Write(buffer, 0, result.Count);
                    if (ms.Length > MaxPayloadBytes) return;
                }
                while (!result.EndOfMessage);

                if (result.MessageType == WebSocketMessageType.Text)
                {
                    var text = Encoding.UTF8.GetString(ms.ToArray());
                    if (TryParseStatusPayload(text, out var payload))
                    {
                        StatusReceived?.Invoke(payload!);
                    }
                }
            }
        }
        catch
        {
            // Client disconnected
        }
        finally
        {
            _wsClients.TryRemove(id, out _);
            try { ws.Dispose(); } catch { }
        }
    }

    private static bool TryParseStatusPayload(string json, out AgentStatusPayload? payload)
    {
        payload = null;
        if (string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            var parsed = JsonSerializer.Deserialize<AgentStatusPayload>(json, JsonOptions);
            if (parsed is null || string.IsNullOrWhiteSpace(parsed.AgentId) || string.IsNullOrWhiteSpace(parsed.State))
                return false;
            if (!AgentStates.Valid.Contains(parsed.State.Trim()))
                return false;
            payload = parsed;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static async Task WriteJsonAsync(HttpListenerResponse resp, int statusCode, string json)
    {
        resp.StatusCode = statusCode;
        resp.ContentType = "application/json; charset=utf-8";
        var bytes = Encoding.UTF8.GetBytes(json);
        resp.ContentLength64 = bytes.Length;
        await resp.OutputStream.WriteAsync(bytes);
        resp.OutputStream.Close();
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        try { _listener?.Close(); } catch { }
        _listener = null;

        foreach (var kv in _wsClients)
        {
            try { kv.Value.Dispose(); } catch { }
        }
        _wsClients.Clear();
    }

    public void Dispose() => Stop();
}
