using System.Text.Json;
using SodorSim.Core;
using SodorSim.Server;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using System.Net.WebSockets;

public class BroadcastTests
{
    sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }
    sealed class Fake : HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage { Content = new StringContent("""
                {"usage":{"prompt_tokens":100,"completion_tokens":20},"choices":[{"message":{"content":"secret-test-token"}}]}
                """) });
        }
    }

    [Fact]
    public async Task BudgetAndSecretsSurviveFailureAndRestart()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString());
        var time = new Clock();
        var ledger = new Ledger(folder, time);
        var fake = new Fake();
        var studio = new Studio(new(fake), ledger, new(time), "secret-test-token", null);
        var role = studio.Roles["narrator"];
        try
        {
            var result = await studio.Decide(new("08:00", "single", [], 0, false, null, [], [], [], [], [], [], []), default);
            Assert.Null(result.Choice);
            Assert.DoesNotContain("secret-test-token", File.ReadAllText(Path.Combine(folder, "spend.json")));
            var charged = ledger.Read().Spent;
            decimal remaining = Ledger.Limit - charged;
            var date = ledger.Reserve(remaining);
            ledger.Settle(date!.Value, remaining, remaining);
            Assert.Null(await studio.Speak(role, "Good morning", default));
            Assert.Equal(1, fake.Calls);
            var restart = new Ledger(folder, time);
            Assert.True(restart.Read().Reached);
            Assert.Null(restart.Reserve(.01m));
            Assert.NotEmpty(Booth.Offline(new("narrator", 10, 1), Snapshot.Capture(new(new Railway()), 1).Vehicles[0]));
            time.Now = time.Now.AddDays(1);
            Assert.Equal(0, restart.Read().Spent);
            Assert.NotNull(restart.Reserve(.01m));
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task OnlyBroadcastSubscribersStartProductionAndCapUsesOfflineProvider()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString());
        var time = new Clock();
        var ledger = new Ledger(folder, time);
        var fake = new Fake();
        var studio = new Studio(new(fake),ledger,new(time),"secret-test-token",null);
        var date = ledger.Reserve(Ledger.Limit);
        ledger.Settle(date!.Value, Ledger.Limit, Ledger.Limit);
        try
        {
            await using var app = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
                builder.ConfigureServices(services => { services.AddSingleton(ledger); services.AddSingleton(studio); }));
            using var http = app.CreateClient();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var token = timeout.Token;
            using var socket = await app.Server.CreateWebSocketClient().ConnectAsync(new("ws://localhost/ws"), token);
            var bytes = new byte[500_000];
            async Task<Envelope<JsonElement>> Receive()
            {
                int size = 0;
                while (true)
                {
                    var packet = await socket.ReceiveAsync(bytes.AsMemory(size), token);
                    size += packet.Count;
                    if (packet.EndOfMessage) return JsonSerializer.Deserialize<Envelope<JsonElement>>(bytes.AsSpan(0,size),Protocol.Json)!;
                }
            }
            for (int snapshots = 0; snapshots < 3;)
                if ((await Receive()).Type == "snapshot") snapshots++;
            Assert.Contains("sodor_broadcast_lines_total 0", await http.GetStringAsync("/metrics", token));
            await socket.SendAsync("broadcast"u8.ToArray(),WebSocketMessageType.Text,true,token);
            bool plan = false;
            while (true)
            {
                var message = await Receive();
                if (message.Type == "broadcast") plan = true;
                if (message.Type != "commentary") continue;
                Assert.True(plan);
                Assert.Equal(JsonValueKind.Null,message.Data.GetProperty("audioUrl").ValueKind);
                Assert.Contains("steady hand",message.Data.GetProperty("text").GetString());
                break;
            }
            Assert.Equal(0,fake.Calls);
            Assert.DoesNotContain("secret-test-token",await http.GetStringAsync("/api/broadcast",token));
            await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure,null,token);
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder,true); }
    }

    [Fact]
    public void VoiceTurnsRespectAudienceAirTimeAndBreakingNews()
    {
        var b = new Booth();
        RailEvent[] race = [new("race", "race", 1)];
        Assert.Null(b.Poll(0, false, race));
        Assert.Equal(0, b.Energy);
        var first = b.Poll(1, true, [])!;
        b.Finish(1, 5);
        Assert.Null(b.Poll(3, true, race));
        Assert.Equal(1, b.Energy);
        var second = b.Poll(7, true, race)!;
        Assert.NotEqual(first.Speaker, second.Speaker);
        Assert.Equal(2, second.Priority);
        b.Finish(7, 3);
        Assert.Null(b.Poll(11, true, race));
        Assert.Null(b.Poll(80, true, race));
        Assert.Equal(0, b.Energy);
    }

    [Fact]
    public void DirectorHoldsShotsAndRotatesEveryLead()
    {
        var d = new Director();
        var state = Snapshot.Capture(new(new Railway()), 1);
        var first = d.Direct(state, 0);
        Assert.Same(first, d.Direct(state with { Events = [new("race", "Thomas and Bertie")] }, 9));
        var leads = Enumerable.Range(0, 12).Select(i => d.Direct(state, i * 15).Slots[0].Target).Distinct().ToArray();
        Assert.Equal(6, leads.Length);
        Assert.Equal("single", Director.Layout(6, 1));
        Assert.Equal("pip", Director.Layout(10, 5));
        Assert.Equal("split", Director.Layout(7, 6));
        Assert.Equal("quad", Director.Layout(9, 7, 6));
        using var plan = JsonDocument.Parse(Protocol.Encode("broadcast", 10, first));
        Assert.Equal(first.Slots[0].Target, plan.RootElement.GetProperty("data").GetProperty("slots")[0].GetProperty("target").GetString());
        var line = new Commentary(3, "narrator", "A new day", "/api/audio/test.mp3", 2, 1);
        var packet = JsonSerializer.Deserialize<Envelope<Commentary>>(Protocol.Encode("commentary", 10, line), Protocol.Json);
        Assert.Equal(line, packet!.Data);
    }

    [Fact]
    public void CacheIsBoundedByBytesAndTime()
    {
        var time = new Clock();
        var clips = new Clips(time, 4);
        clips.Add("a", [1, 2]);
        clips.Add("b", [1, 2, 3]);
        Assert.Null(clips.Get("a"));
        Assert.NotNull(clips.Get("b"));
        time.Now = time.Now.AddMinutes(11);
        Assert.Null(clips.Get("b"));
    }
}
