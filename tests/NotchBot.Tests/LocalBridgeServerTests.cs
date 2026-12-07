using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using NotchBot.Core.Bridge;

namespace NotchBot.Tests;

public sealed class LocalBridgeServerTests
{
    private static int GetFreePort()
    {
        using var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        return ((IPEndPoint)l.LocalEndpoint).Port;
    }

    [Fact]
    public void AgentStateStore_ExpiresStaleThinkingAfterTtl()
    {
        var store = new AgentStateStore();
        var t0 = DateTimeOffset.UtcNow;
        store.Upsert(new AgentStatusPayload("ag-1", "Antigravity", "thinking", "Working...", TtlSeconds: 120), t0);

        Assert.Equal("thinking", store.GetPrimaryActive()?.State);
        Assert.False(store.ExpireStale(t0.AddSeconds(60)));
        Assert.True(store.ExpireStale(t0.AddSeconds(121)));
        Assert.Equal("idle", store.GetPrimaryActive()?.State);
    }

    [Fact]
    public async Task BridgeServer_HandlesHealthValidPostMalformedOversizedAndPortConflict()
    {
        var port = GetFreePort();
        using var server = new LocalBridgeServer();
        var (started, err) = await server.StartAsync(port);
        Assert.True(started, err);

        // Port conflict test (Review Focus #4)
        using var conflictServer = new LocalBridgeServer();
        var (started2, err2) = await conflictServer.StartAsync(port);
        Assert.False(started2);
        Assert.False(string.IsNullOrWhiteSpace(err2));

        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };

        // Health
        var health = await http.GetAsync("/api/v1/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);

        // Valid status POST
        AgentStatusPayload? received = null;
        server.StatusReceived += p => received = p;
        var valid = await http.PostAsync("/api/v1/status",
            new StringContent("{\"agentId\":\"a1\",\"agentName\":\"Antigravity\",\"state\":\"thinking\",\"message\":\"Hi\"}", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        Assert.Equal("thinking", received?.State);

        // Malformed / unknown state (Review Focus #5)
        var bad = await http.PostAsync("/api/v1/status",
            new StringContent("{\"agentId\":\"a1\",\"state\":\"bogus\"}", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        // Oversized > 64KB (Review Focus #5)
        var huge = new string('x', 70000);
        var tooLarge = await http.PostAsync("/api/v1/status",
            new StringContent($"{{\"agentId\":\"a1\",\"state\":\"thinking\",\"message\":\"{huge}\"}}", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, tooLarge.StatusCode);
    }

    [Fact]
    public async Task BridgeServer_WebSocketReceivesStatusAndPushesUserPrompt()
    {
        var port = GetFreePort();
        using var server = new LocalBridgeServer();
        var (started, _) = await server.StartAsync(port);
        Assert.True(started);

        var tcs = new TaskCompletionSource<AgentStatusPayload>();
        server.StatusReceived += p => tcs.TrySetResult(p);

        using var client = new ClientWebSocket();
        await client.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/api/v1/ws"), CancellationToken.None);

        var msg = Encoding.UTF8.GetBytes("{\"agentId\":\"ws-1\",\"agentName\":\"Claude\",\"state\":\"thinking\",\"message\":\"Scanning\"}");
        await client.SendAsync(new ArraySegment<byte>(msg), WebSocketMessageType.Text, true, CancellationToken.None);

        var received = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal("ws-1", received.AgentId);

        var sent = await server.SendUserPromptAsync("fix build", "ws-1");
        Assert.True(sent);

        var buf = new byte[1024];
        var res = await client.ReceiveAsync(new ArraySegment<byte>(buf), CancellationToken.None);
        var back = Encoding.UTF8.GetString(buf, 0, res.Count);
        Assert.Contains("fix build", back);
    }
}
