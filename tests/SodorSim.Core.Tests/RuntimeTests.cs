using System.Net.WebSockets;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using SodorSim.Core;

public class RuntimeTests
{
    [Fact]
    public void SnapshotUsesPortableVersionedFields()
    {
        var sim = new Simulation(new Railway());
        sim.Tick();
        using var doc = JsonDocument.Parse(Protocol.Encode("snapshot", sim.Ticks, Snapshot.Capture(sim, 1)));
        var root = doc.RootElement;
        Assert.Equal(2, root.GetProperty("v").GetInt32());
        Assert.NotEmpty(root.GetProperty("data").GetProperty("jobs").EnumerateArray());
        Assert.Equal("snapshot", root.GetProperty("type").GetString());
        Assert.Equal(1, root.GetProperty("tick").GetInt64());
        var vehicles = root.GetProperty("data").GetProperty("vehicles");
        var engine = vehicles.EnumerateArray().Single(v => v.GetProperty("id").GetString() == "thomas");
        Assert.Equal(sim.EnginePose.Position.X, engine.GetProperty("position").GetProperty("x").GetDouble());
        Assert.Equal(sim.Steam.Exhaust, engine.GetProperty("steam").GetProperty("exhaustRate").GetDouble());
        Assert.Equal("Dryaw", engine.GetProperty("duty").GetProperty("nextStop").GetString());
        Assert.Equal("thomas", engine.GetProperty("consist").GetString());
    }

    [Fact]
    public async Task LiveStreamAdvancesBesideANonReadingClient()
    {
        await using var app = new WebApplicationFactory<Program>();
        using var http = app.CreateClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var token = timeout.Token;
        Assert.Equal("ok", await http.GetStringAsync("/healthz", token));
        var uri = new Uri("ws://localhost/ws");
        using var slow = await app.Server.CreateWebSocketClient().ConnectAsync(uri, token);
        using var fast = await app.Server.CreateWebSocketClient().ConnectAsync(uri, token);
        async Task<JsonElement> Read()
        {
            using var bytes = new MemoryStream();
            var buffer = new byte[4096];
            while (true)
            {
                var part = await fast.ReceiveAsync(buffer, token);
                Assert.Equal(WebSocketMessageType.Text, part.MessageType);
                bytes.Write(buffer, 0, part.Count);
                if (part.EndOfMessage) return JsonSerializer.Deserialize<JsonElement>(bytes.ToArray());
            }
        }
        var hello = await Read();
        Assert.Equal("hello", hello.GetProperty("type").GetString());
        Assert.Equal(20, hello.GetProperty("data").GetProperty("tickRate").GetInt32());
        var world = await Read();
        Assert.Equal("world", world.GetProperty("type").GetString());
        Assert.NotEmpty(world.GetProperty("data").GetProperty("blocks").EnumerateArray());
        long tick = -1;
        for (int count = 0; count < 5;)
        {
            var frame = await Read();
            if (frame.GetProperty("type").GetString() == "event") continue;
            Assert.Equal("snapshot", frame.GetProperty("type").GetString());
            long current = frame.GetProperty("tick").GetInt64();
            Assert.True(current > tick);
            tick = current;
            count++;
        }
        Assert.Contains("sodor_clients 2", await http.GetStringAsync("/metrics", token));
        Assert.Equal("ready", await http.GetStringAsync("/readyz", token));
        await fast.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, token);
        await slow.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, token);
    }
}
