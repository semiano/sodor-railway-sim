using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using SodorSim.Core;
using SodorSim.Server;

public sealed class DirectorTests : IDisposable
{
    static readonly Direction Pick = new("split2", [new("bertie", "Cab-side"), new("thomas", "Overhead")],
        "Contrast road and rail.", "Playful", "Compare the two routes",
        [new("thin_controller", "Bertie has no rails to follow!", "Lift on rails", 0),
         new("fat_controller", "No, but he's got a route.", "Smiling, stress route", 210)]);
    readonly Snapshot frame = Snapshot.Capture(new(new Railway()), 1);
    readonly string folder = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString());
    Ledger Ledger => new(folder, TimeProvider.System);
    public void Dispose() { if (Directory.Exists(folder)) Directory.Delete(folder, true); }

    sealed class Brain : INarrator
    {
        public bool Enabled { get; init; } = true;
        public int Calls;
        public Func<Task<BrainResult>> Answer { get; init; } = () => Task.FromResult(new BrainResult(Pick, .003m));
        public Task<BrainResult> Decide(Situation scene, CancellationToken token)
        {
            Interlocked.Increment(ref Calls);
            return Answer();
        }
    }

    Broadcast Poll(BroadcastDesk desk, double now, Snapshot? state = null) =>
        desk.Poll(state ?? frame, now, CancellationToken.None, false, 1, []);

    async Task<Broadcast> Cut(BroadcastDesk desk, double now, Snapshot? state = null)
    {
        var plan = Poll(desk, now, state);
        for (int i = 0; desk.AwaitingDirection && i < 100; i++)
        {
            await Task.Delay(5);
            plan = Poll(desk, now + .1, state);
        }
        Assert.False(desk.AwaitingDirection);
        return plan;
    }

    [Fact]
    public async Task AIDirectsBothPanesAndNonUrgentEventCannotCutInsideHold()
    {
        var brain = new Brain();
        var desk = new BroadcastDesk(brain, Ledger);
        Poll(desk, 0);
        var plan = await Cut(desk, 5);
        Assert.Equal("ai", plan.Source);
        Assert.Equal("split", plan.Layout);
        Assert.Equal(Pick.Panes, plan.Slots.Select(s => new Pane(s.Target, s.Shot)));
        Assert.Equal(Pick, desk.ConsumeCue());
        Assert.Null(desk.ConsumeCue());
        Assert.Same(plan, Poll(desk, 8, frame with { Events = [new("coupling", "Toby", 1)] }));
        Assert.Equal(1, brain.Calls);
    }

    [Fact]
    public async Task UrgentInterruptCanChangeFocusButNotFlashBetweenLayouts()
    {
        var next = Pick;
        var brain = new Brain { Answer = () => Task.FromResult(new BrainResult(next, 0)) };
        var desk = new BroadcastDesk(brain, Ledger);
        Poll(desk, 0);
        var first = await Cut(desk, 5);
        next = Pick with { Layout = "single", Panes = [new("toby", "Chase")] };
        var changed = await Cut(desk, 9.1, frame with { Events = [new("bump", "Toby", 1)] });
        Assert.Equal("rules-repair", changed.Source);
        Assert.Equal(first.Layout, changed.Layout);
        Assert.Equal("toby", changed.Slots[0].Target);
        Assert.Equal(2, changed.Slots.Length);
        Assert.Null(desk.Cue);
    }

    [Theory]
    [InlineData("unknown", "Trackside", "single")]
    [InlineData("bertie", "Trackside", "quad")]
    [InlineData("bertie", "Panorama", "single")]
    [InlineData("bertie", "Trackside", "split2")]
    public async Task InvalidPlansNeverReachViewers(string subject, string shot, string layout)
    {
        Pane pane = new(subject, shot);
        var bad = Pick with { Layout = layout, Panes = layout == "split2" ? [pane, pane] : [pane] };
        var brain = new Brain { Answer = () => Task.FromResult(new BrainResult(bad, .002m)) };
        var desk = new BroadcastDesk(brain, Ledger);
        Poll(desk, 0);
        var plan = await Cut(desk, 5);
        Assert.Equal("rules-fallback", plan.Source);
        Assert.Equal(.002m, plan.CostUsd);
        Assert.Null(desk.Cue);
    }

    [Fact]
    public async Task WorkerCannotBlockTheWorldOrApplyLateOutput()
    {
        var response = new TaskCompletionSource<BrainResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var brain = new Brain { Answer = () => response.Task };
        var desk = new BroadcastDesk(brain, Ledger);
        var initial = Poll(desk, 0);
        try
        {
            var work = Task.Run(() =>
            {
                for (int i = 50; i < 90; i++) Assert.Same(initial, Poll(desk, i / 10d));
                return Poll(desk, 9.5);
            });
            var fallback = await work.WaitAsync(TimeSpan.FromSeconds(2));
            Assert.Equal("rules-fallback", fallback.Source);
            Assert.Contains("Timeout", fallback.Rationale);
            response.SetResult(new(Pick, 0));
            Assert.Same(fallback, Poll(desk, 10));
        }
        finally { response.TrySetCanceled(); }
    }

    [Fact]
    public async Task FastForwardDiscardsStaleReport()
    {
        var desk = new BroadcastDesk(new Brain(), Ledger);
        Poll(desk, 0);
        Poll(desk, 5);
        var plan = await Cut(desk, 5.5, frame with { SimTime = 30 });
        Assert.Equal("rules-fallback", plan.Source);
        Assert.Contains("Stale", plan.Rationale);
    }

    [Fact]
    public async Task ProviderErrorFallsBack()
    {
        var desk = new BroadcastDesk(new Brain { Answer = () => throw new HttpRequestException() }, Ledger);
        Poll(desk, 0);
        var plan = await Cut(desk, 5);
        Assert.Equal("rules-fallback", plan.Source);
        Assert.Contains("Provider error", plan.Rationale);
    }

    [Fact]
    public void NoKeyNoViewerOrProtectedVoiceBudgetNeverDispatch()
    {
        var noKey = new Brain { Enabled = false };
        var desk = new BroadcastDesk(noKey, Ledger);
        Poll(desk, 0);
        Assert.Contains("No key", Poll(desk, 15).Rationale);
        Assert.Equal(0, noKey.Calls);
        var brain = new Brain();
        var ledger = Ledger;
        desk = new(brain, ledger);
        desk.Poll(frame, 0, null, false, 1, []);
        desk.Poll(frame, 30, null, false, 1, []);
        Assert.NotNull(ledger.Reserve(Ledger.Limit - Ledger.VoiceReserve));
        Assert.Contains("Voice reserve", Poll(desk, 45).Rationale);
        Assert.False(ledger.Read().Reached);
        Assert.NotNull(ledger.Reserve(Ledger.VoiceReserve));
        ledger.Settle(ledger.Read().Date, Ledger.VoiceReserve, Ledger.VoiceReserve);
        Assert.Contains("Budget reached", Poll(desk, 60).Rationale);
        Assert.Equal(0, brain.Calls);
    }

    [Fact]
    public async Task RepeatingTheSamePairForcesAnOverdueSubjectOnScreen()
    {
        var desk = new BroadcastDesk(new Brain(), Ledger);
        Poll(desk, 0);
        await Cut(desk, 5);
        Poll(desk, 6);
        var plan = await Cut(desk, 92);
        Assert.Equal("rules-repair", plan.Source);
        Assert.Contains("Airtime", plan.Rationale);
        Assert.Contains(plan.Slots, slot => !Pick.Panes.Any(p => p.Target == slot.Target));
        Assert.Null(desk.Cue);
    }

    sealed class Provider : HttpMessageHandler
    {
        public string? Body;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Body = await request.Content!.ReadAsStringAsync(token);
            var content = JsonSerializer.Serialize(Pick, Protocol.Json);
            return new()
            {
                Content = JsonContent.Create(new
                {
                    usage = new { prompt_tokens = 300, completion_tokens = 100 },
                    choices = new[] { new { message = new { content } } }
                })
            };
        }
    }

    [Fact]
    public async Task StrictDecisionUsesSharedPersistentBudgetAndOneCallForLine()
    {
        var provider = new Provider();
        var studio = new Studio(new(provider), Ledger, new(TimeProvider.System), "test-credential", null);
        var desk = new BroadcastDesk(studio, Ledger);
        Poll(desk, 0);
        var plan = await Cut(desk, 5);
        Assert.Equal("ai", plan.Source);
        Assert.Equal(Pick.Lines, desk.Cue?.Lines);
        using var request = JsonDocument.Parse(provider.Body!);
        var schema = request.RootElement.GetProperty("response_format").GetProperty("json_schema");
        Assert.True(schema.GetProperty("strict").GetBoolean());
        Assert.Equal(.0016m, plan.CostUsd);
        var budget = Ledger.Read();
        Assert.Equal(plan.CostUsd, budget.Director);
        Assert.Equal(budget.Spent, budget.Director);
        Assert.Equal(0, budget.Commentary);
    }

    sealed class Speech : HttpMessageHandler
    {
        public readonly List<string> Requests = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Requests.Add(await request.Content!.ReadAsStringAsync(token));
            var audio = new byte[48000];
            "ID3"u8.CopyTo(audio);
            return new() { Content = new ByteArrayContent(audio) };
        }
    }

    [Fact]
    public async Task NarratorReceivesTenExchangesAndOnlyRecentVerifiedStats()
    {
        var provider = new Provider();
        var memory = new BoothMemory();
        for (int n = 0; n < 11; n++)
            memory.Remember([new("thin_controller", $"Callback number {n}.", "Quiet", 0)]);
        memory.Observe(new("race", "Race", 0));
        memory.Observe(new("race", "Race", 100));
        memory.Observe(new("scheme", "Scheme", 101));
        var studio = new Studio(new(provider), Ledger, new(TimeProvider.System), "test-credential", null);
        await studio.Decide(new("08:01", "single", [], 10, false, null, [], [], [], [],
            memory.Recent.ToArray(), [], memory.Stats((long)(3600 / Simulation.Dt))), default);
        using var request = JsonDocument.Parse(provider.Body!);
        var scene = request.RootElement.GetProperty("messages")[1].GetProperty("content").GetString();
        Assert.DoesNotContain("Callback number 0.", scene);
        Assert.Contains("Callback number 1.", scene);
        Assert.Contains("Callback number 10.", scene);
        using var report = JsonDocument.Parse(scene!);
        Assert.Contains("callback", report.RootElement.GetProperty("retiredHooks")
            .EnumerateArray().Select(w => w.GetString()));
        Assert.Contains("Thomas vs Bertie race starts: 1", scene);
        Assert.Contains("Diesel schemes: 1", scene);
    }

    [Fact]
    public void AirtimeCannotBecomeAPassengerCount()
    {
        string[] stats = ["Thomas stops: 8"];
        Assert.True(BoothMemory.UnverifiedCount("Eight aboard Thomas.", stats));
        Assert.True(BoothMemory.UnverifiedCount("Thomas has 8 passengers.", stats));
        Assert.True(BoothMemory.UnverifiedCount("Thomas has 9 stops.", stats));
        Assert.False(BoothMemory.UnverifiedCount("Thomas has made 8 stops.", stats));
    }

    [Fact]
    public async Task InvalidExchangeIsRejectedBeforeSpeech()
    {
        foreach (var lines in new Turn[][] {
                [Pick.Lines[0]], [Pick.Lines[0], Pick.Lines[1] with { GapMs = 401 }],
                [Pick.Lines[0], Pick.Lines[1] with { Speaker = "guest" }],
                [Pick.Lines[0], Pick.Lines[1] with { Delivery = "" }] })
        {
            var brain = new Brain { Answer = () => Task.FromResult(new BrainResult(Pick with { Lines = lines }, .002m)) };
            var desk = new BroadcastDesk(brain, Ledger);
            Poll(desk, 0);
            Assert.Equal("rules-fallback", (await Cut(desk, 5)).Source);
            Assert.Null(desk.Cue);
        }
        Assert.True(BroadcastDesk.Valid(Pick with { Lines = [] }, frame));
    }

    [Fact]
    public async Task RepeatedOpenerMutesScriptButKeepsGuardedPicture()
    {
        var desk = new BroadcastDesk(new Brain(), Ledger);
        var recent = new[] { "fat_controller: BERTIE, has no passengers here." };
        Poll(desk, 0);
        desk.Poll(frame, 5, default(CancellationToken), false, 1, recent);
        for (int i = 0; i < 100 && desk.AwaitingDirection; i++)
        {
            await Task.Delay(5);
            desk.Poll(frame, 5.1, default(CancellationToken), false, 1, recent);
        }
        Assert.Equal("ai", desk.Plan?.Source);
        Assert.Empty(desk.Cue!.Lines);
        Assert.Equal(1, desk.Rejections);
        Assert.True(BoothMemory.Repeats(["narrator: Look, he has no rails to follow."], Pick.Lines));
        Assert.False(BoothMemory.Repeats(["narrator: Bertie takes the road."], Pick.Lines));
    }

    [Fact]
    public async Task PreRenderedExchangeCannotOutliveItsStory()
    {
        var speech = new Speech();
        var ledger = Ledger;
        var studio = new Studio(new(speech), ledger, new(TimeProvider.System), "test-credential", null);
        var desk = new BroadcastDesk(new Brain(), ledger, studio);
        var first = Poll(desk, 0);
        for (int i = 0; i < 100 && desk.Prepared == 0; i++)
        {
            Assert.Same(first, desk.Poll(frame, 5, CancellationToken.None, true, 1, [], preRoll: true));
            await Task.Delay(5);
        }
        Assert.Equal(1, desk.Prepared);
        var plan = await Cut(desk, 7, frame with { SimTime = 22 });
        Assert.Contains("Stale exchange", plan.Rationale);
        Assert.Null(desk.Cue);
        Assert.Equal(0, desk.Hits);
    }

    [Fact]
    public async Task PausedAudienceDoesNotStartDirectionOrVoiceWork()
    {
        var brain = new Brain();
        var speech = new Speech();
        var ledger = Ledger;
        var studio = new Studio(new(speech), ledger, new(TimeProvider.System), "test-credential", null);
        await using var app = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.AddSingleton(ledger);
                services.AddSingleton(studio);
                services.AddSingleton<INarrator>(brain);
            }));
        var world = app.Services.GetRequiredService<WorldService>();
        world.Configure(new(null, true));
        var budget = ledger.Read();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        using var socket = await app.Server.CreateWebSocketClient().ConnectAsync(new("ws://localhost/ws"), timeout.Token);
        await socket.SendAsync("broadcast"u8.ToArray(), WebSocketMessageType.Text, true, timeout.Token);
        await Task.Delay(5500, timeout.Token);
        Assert.Contains("sodor_broadcast_viewers 1", world.BroadcastMetrics);
        Assert.Equal(0, brain.Calls);
        Assert.Empty(speech.Requests);
        Assert.Equal(budget, ledger.Read());
        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, timeout.Token);
    }

    [Fact]
    public async Task ServerSendsBundledLineStraightToSelectedVoice()
    {
        var brain = new Brain();
        var speech = new Speech();
        var ledger = Ledger;
        var studio = new Studio(new(speech), ledger, new(TimeProvider.System), "test-credential", null);
        await using var app = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.AddSingleton(ledger);
                services.AddSingleton(studio);
                services.AddSingleton<INarrator>(brain);
            }));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var token = timeout.Token;
        using var socket = await app.Server.CreateWebSocketClient().ConnectAsync(new("ws://localhost/ws"), token);
        await socket.SendAsync("broadcast"u8.ToArray(), WebSocketMessageType.Text, true, token);
        var buffer = new byte[500_000];
        while (true)
        {
            int n = 0;
            WebSocketReceiveResult part;
            do
            {
                part = await socket.ReceiveAsync(new ArraySegment<byte>(buffer, n, buffer.Length - n), token);
                n += part.Count;
            } while (!part.EndOfMessage);
            var packet = JsonSerializer.Deserialize<Envelope<JsonElement>>(buffer.AsSpan(0, n), Protocol.Json)!;
            if (packet.Type != "commentary") continue;
            Assert.Equal("thin_controller", packet.Data.GetProperty("speaker").GetString());
            Assert.Equal(Pick.Lines[0].Text, packet.Data.GetProperty("text").GetString());
            Assert.NotNull(packet.Data.GetProperty("audioUrl").GetString());
            Assert.Equal(Pick.Lines.Length, speech.Requests.Count);
            using var body = JsonDocument.Parse(speech.Requests.First());
            Assert.Equal(studio.Roles[Pick.Lines[0].Speaker].Voice, body.RootElement.GetProperty("voice").GetString());
            Assert.Equal(Pick.Lines[0].Text, body.RootElement.GetProperty("input").GetString());
            Assert.Contains(Pick.Tone, body.RootElement.GetProperty("instructions").GetString());
            Assert.Contains(Pick.Lines[0].Delivery, body.RootElement.GetProperty("instructions").GetString());
            Assert.Equal(1, brain.Calls);
            Assert.Equal(0, ledger.Read().Commentary);
            Assert.True(ledger.Read().Tts > 0);
            break;
        }
        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, token);
    }
}
