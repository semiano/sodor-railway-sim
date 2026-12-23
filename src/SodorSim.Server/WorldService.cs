using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.WebSockets;
using System.Threading.Channels;
using System.Text.Json;
using SodorSim.Core;

namespace SodorSim.Server;

public record Settings(double? TimeScale, bool? Paused);
public record PauseRequest(bool? Paused);
public record Frame(long Tick, double SimTime, byte[] Bytes);

public sealed class WorldService : BackgroundService
{
    readonly Simulation sim = new(new Railway());
    readonly ConcurrentDictionary<Guid, Outbox> clients = new();
    readonly SemaphoreSlim slots;
    readonly double interval;
    double rate;
    readonly object writer = new();
    bool paused;
    TimeSpan previous;
    long overruns, heartbeat;
    double stepMs;
    volatile Frame latest;
    public Frame Latest => latest;
    public byte[] Map { get; }
    public bool Ready => heartbeat != 0 && Stopwatch.GetElapsedTime(Interlocked.Read(ref heartbeat)).TotalSeconds < 5;
    public string Metrics => FormattableString.Invariant($"""
        sodor_tick_overruns_total {Interlocked.Read(ref overruns)}
        sodor_step_ms {Volatile.Read(ref stepMs):F5}
        sodor_clients {clients.Count}
        sodor_block_conflicts_total {sim.Dispatcher.Conflicts}
        sodor_crossing_conflicts_total {sim.Dispatcher.CrossingConflicts}

        """);

    readonly BroadcastDesk director;
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly Studio studio;
    readonly Ledger ledger;
    readonly ConcurrentQueue<Broadcast> log = new();
    readonly Booth booth = new();
    readonly Queue<string> memory = new();
    volatile Broadcast? plan;
    long sequence, aiDecisions, fallbacks, repairs;
    int lastLatency;
    Task<Commentary>? pending;
    double holdUntil;
    CancellationTokenSource? session;
    int Viewers => clients.Values.Count(c => c.Watching);
    public object Control => new { plan, decisions = log.Reverse(), viewers = Viewers, booth.Energy,
        budget = ledger.Read(), limit = Ledger.Limit, configured = studio.Enabled };
    public string BroadcastMetrics => MetricsFor(ledger.Read());
    string MetricsFor(Ledger.Entry budget) => FormattableString.Invariant($"""
        sodor_broadcast_viewers {Viewers}
        sodor_broadcast_energy {booth.Energy:F3}
        sodor_broadcast_spend_usd {budget.Spent:F9}
        sodor_broadcast_budget_reached {(budget.Reached ? 1 : 0)}
        sodor_broadcast_lines_total {sequence}
        sodor_director_ai_decisions {aiDecisions}
        sodor_director_fallbacks {fallbacks}
        sodor_director_repairs {repairs}
        sodor_director_latency_ms {lastLatency}
        sodor_director_spend_usd {budget.Director:F9}
        sodor_commentary_spend_usd {budget.Commentary:F9}
        sodor_tts_spend_usd {budget.Tts:F9}

        """);

    public WorldService(IConfiguration config, Studio studio, Ledger ledger, IDirectorBrain brain)
    {
        this.studio = studio;
        this.ledger = ledger;
        director = new(brain, ledger);
        rate = config.GetValue("SODOR_TIME_SCALE", 1d);
        int hz = config.GetValue("SODOR_SNAPSHOT_HZ", 10);
        int max = config.GetValue("SODOR_MAX_CLIENTS", 16);
        if (!double.IsFinite(rate) || rate is <= 0 or > 64 || hz is < 1 or > 20 || max is < 1 or > 1024)
            throw new InvalidOperationException("Invalid time scale, snapshot frequency or client limit");
        interval = 1d / hz;
        slots = new(max, max);
        Map = Protocol.Encode("world", 0, World.Describe(sim.Data));
        latest = Capture();
        sim.Event += e =>
        {
            var bytes = Protocol.Encode("event", sim.Ticks, e);
            foreach (var box in clients.Values) box.Publish(bytes, false);
        };
    }
    public void Configure(Settings settings)
    {
        lock (writer)
        {
            if (settings.TimeScale.HasValue) rate = settings.TimeScale.Value;
            if (settings.Paused is not bool pause || paused == pause) return;
            paused = pause;
            if (paused)
            {
                clock.Stop();
                StopProduction();
                director.Suspend();
            }
            else clock.Start();
            Publish(refresh: true);
        }
    }
    void StopProduction()
    {
        session?.Cancel();
        session?.Dispose();
        session = null;
        pending = null;
        holdUntil = 0;
    }
    void Publish(bool refresh)
    {
        if (refresh) latest = Capture();
        foreach (var box in clients.Values) box.Publish(latest.Bytes, true);
    }
    Frame Capture()
    {
        var state = Snapshot.Capture(sim, paused ? 0 : rate);
        if (paused) return new(sim.Ticks, sim.Time, Protocol.Encode("snapshot", sim.Ticks, state));
        double now = clock.Elapsed.TotalSeconds;
        bool watching = Viewers > 0;
        if (!watching)
        {
            StopProduction();
            booth.Poll(now, false, []);
        }
        else session ??= new();
        if (pending is { IsCompleted: true })
        {
            if (session != null && pending.IsCompletedSuccessfully)
            {
                var line = pending.Result;
                memory.Enqueue($"{line.Speaker}: {line.Text}");
                holdUntil = now + line.Duration;
                if (memory.Count > 6) memory.Dequeue();
                booth.Finish(now, line.Duration);
                var bytes = Protocol.Encode("commentary", sim.Ticks, line);
                foreach (var box in clients.Values.Where(b => b.Watching)) box.Publish(bytes, false);
            }
            pending = null;
        }
        var current = director.Poll(state, now, session?.Token, pending != null || now < holdUntil, booth.Energy, memory);
        if (current != plan)
        {
            plan = current;
            if (current.Source == "ai") aiDecisions++;
            else if (current.Source == "rules-repair") repairs++;
            else fallbacks++;
            lastLatency = current.LatencyMs;
            log.Enqueue(current);
            if (log.Count > 20) log.TryDequeue(out _);
            Console.WriteLine($"Director {JsonSerializer.Serialize(current, Protocol.Json)}");
            var bytes = Protocol.Encode("broadcast", sim.Ticks, current);
            foreach (var box in clients.Values.Where(b => b.Watching)) box.Publish(bytes, false);
        }
        if (session != null && pending == null && !director.AwaitingDirection && director.Cue?.Speaker != "silence")
        {
            var visible = current.Slots.Select(s => state.Vehicles.First(v => v.Id == s.Target)).ToArray();
            var events = state.Events.Where(e => state.SimTime - e.Tick * Simulation.Dt < 10 &&
                Director.Heat(e.Kind) > 0 && visible.Any(v => e.Text.Contains(v.Name))).ToArray();
            if (booth.Poll(now, true, events) is Cue cue)
            {
                var token = session.Token;
                var id = ++sequence;
                var direction = director.ConsumeCue();
                if (direction != null) cue = cue with { Speaker = direction.Speaker };
                var recent = memory.ToArray();
                pending = Task.Run(() => Produce(id, cue, visible, events, direction, recent, token), token);
            }
        }
        return new(sim.Ticks, sim.Time, Protocol.Encode("snapshot", sim.Ticks, state));
    }

    async Task<Commentary> Produce(long id, Cue cue, VehicleState[] visible, RailEvent[] events,
        Direction? direction, string[] recent, CancellationToken token)
    {
        try
        {
            if (studio.Enabled && !ledger.Read().Reached)
            {
                var role = studio.Roles[cue.Speaker];
                var context = JsonSerializer.Serialize(new
                {
                    onScreen = visible.Select(v => new { v.Name, job = v.Duty?.Name, action = v.Duty?.Action,
                        place = RailwayLanguage.Place(v.Duty?.Target ?? ""), speedMps = Math.Round(v.Speed, 1),
                        thought = cue.Speaker == "narrator" && !recent.Any(m => m.Contains(v.Name)) ? v.Thought : null }),
                    events, recentLines = recent, angle = direction?.Angle
                });
                var text = direction?.Line ?? await studio.Write(role, context, cue.Words, token);
                if (text != null && !recent.Any(m => m.EndsWith(": " + text, StringComparison.Ordinal)) && !token.IsCancellationRequested)
                {
                    var clip = await studio.Speak(role, text, token);
                    if (clip != null) return new(id, cue.Speaker, text, $"/api/audio/{clip.Value.Id}.mp3",
                        clip.Value.Bytes.Length / 16000d, cue.Priority);
                }
            }
        }
        catch (Exception) { Console.WriteLine("Commentary unavailable; using captions."); }
        var fallback = Booth.Offline(cue, visible[0]);
        return new(id, cue.Speaker, fallback, null, Math.Max(3, fallback.Length / 14d), cue.Priority);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(10));
        long last = Stopwatch.GetTimestamp();
        double debt = 0, broadcast = 0;
        previous = clock.Elapsed;
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            lock (writer)
            {
                long now = Stopwatch.GetTimestamp();
                if (!paused) Step();
                Interlocked.Exchange(ref heartbeat, now);
                broadcast += Stopwatch.GetElapsedTime(last, now).TotalSeconds;
                last = now;
                if (broadcast < interval) continue;
                broadcast %= interval;
                Publish(refresh: !paused);
            }
        }

        void Step()
        {
            var now = clock.Elapsed;
            debt += (now - previous).TotalSeconds * rate;
            previous = now;
            const int cap = 32;
            if (debt > cap * Simulation.Dt)
            {
                debt = cap * Simulation.Dt;
                Interlocked.Increment(ref overruns);
            }
            while (debt >= Simulation.Dt)
            {
                long start = Stopwatch.GetTimestamp();
                sim.Tick();
                Volatile.Write(ref stepMs, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                debt -= Simulation.Dt;
            }
        }
    }

    public async Task Connect(HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest) { context.Response.StatusCode = 400; return; }
        if (!slots.Wait(0)) { context.Response.StatusCode = 503; return; }
        var id = Guid.NewGuid();
        try
        {
            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
            var box = new Outbox();
            clients[id] = box;
            var frame = Latest;
            var hello = Protocol.Encode("hello", frame.Tick, new { sessionId = id, frame.SimTime, tickRate = 1 / Simulation.Dt });
            var sender = box.Send(socket, hello, Map, stop.Token);
            var reader = Receive(socket, box, stop.Token);
            await Task.WhenAny(reader, sender);
            stop.Cancel();
            await Task.WhenAll(reader, sender);
            if (socket.State == WebSocketState.CloseReceived)
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or IOException) { }
        finally
        {
            clients.TryRemove(id, out _);
            slots.Release();
        }
    }
    async Task Receive(WebSocket socket, Outbox box, CancellationToken stop)
    {
        var buffer = new byte[1024];
        while (true)
        {
            var msg = await socket.ReceiveAsync(buffer, stop);
            if (msg.MessageType == WebSocketMessageType.Close) break;
            if (!msg.EndOfMessage || msg.MessageType != WebSocketMessageType.Text) continue;
            string mode = System.Text.Encoding.UTF8.GetString(buffer, 0, msg.Count);
            if (mode == "free") box.Watching = false;
            if (mode == "broadcast" && !box.Watching)
            {
                box.Watching = true;
                if (plan != null) box.Publish(Protocol.Encode("broadcast", Latest.Tick, plan), false);
            }
        }
    }
}

// Only the socket writer awaits I/O. Events and replaceable snapshots have separate budgets.
sealed class Outbox
{
    public volatile bool Watching;
    readonly Channel<bool> wake = Channel.CreateBounded<bool>(1);
    readonly Channel<byte[]> events = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(32)
        { FullMode = BoundedChannelFullMode.DropOldest });
    byte[]? latest;
    public void Publish(byte[] bytes, bool snapshot)
    {
        if (snapshot) Interlocked.Exchange(ref latest, bytes);
        else events.Writer.TryWrite(bytes);
        wake.Writer.TryWrite(true);
    }
    public async Task Send(WebSocket socket, byte[] hello, byte[] map, CancellationToken stop)
    {
        Task Write(byte[] bytes) => socket.SendAsync(bytes, WebSocketMessageType.Text, true, stop);
        await Write(hello);
        await Write(map);
        await foreach (var _ in wake.Reader.ReadAllAsync(stop))
        {
            for (int i = 0; i < 32 && events.Reader.TryRead(out var e); i++) await Write(e);
            if (Interlocked.Exchange(ref latest, null) is { } frame) await Write(frame);
        }
    }
}
