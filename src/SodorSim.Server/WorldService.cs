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
    volatile Broadcast? plan;
    long sequence, aiDecisions, fallbacks, repairs;
    int lastLatency;
    long exchanges, scripted, spoken;
    double holdUntil;
    CancellationTokenSource? session;
    int Viewers => clients.Values.Count(c => c.Watching);
    public object Control => new { plan, decisions = log.Reverse(), viewers = Viewers, booth.Energy,
        budget = ledger.Read(), limit = Ledger.Limit, configured = studio.Enabled, exchanges, spoken,
        rejects = director.Rejections, pipeline = Pipeline };
    double Pipeline => director.Prepared == 0 ? 0 : (double)director.Hits / director.Prepared;
    public string BroadcastMetrics => MetricsFor(ledger.Read());
    string MetricsFor(Ledger.Entry budget) => FormattableString.Invariant($"""
        sodor_broadcast_viewers {Viewers}
        sodor_broadcast_energy {booth.Energy:F3}
        sodor_broadcast_spend_usd {budget.Spent:F9}
        sodor_broadcast_budget_reached {(budget.Reached ? 1 : 0)}
        sodor_broadcast_lines_total {sequence}
        sodor_broadcast_exchanges_total {exchanges}
        sodor_broadcast_lines_spoken_total {spoken}
        sodor_broadcast_average_lines {(exchanges == 0 ? 0 : (double)scripted / exchanges):F3}
        sodor_broadcast_repetition_rejects_total {director.Rejections}
        sodor_broadcast_pipeline_hit_rate {Pipeline:F3}
        sodor_narrator_ai_decisions {aiDecisions}
        sodor_narrator_fallbacks {fallbacks}
        sodor_narrator_repairs {repairs}
        sodor_narrator_latency_ms {lastLatency}
        sodor_narrator_spend_usd {budget.Director:F9}
        sodor_director_ai_decisions {aiDecisions}
        sodor_director_fallbacks {fallbacks}
        sodor_director_repairs {repairs}
        sodor_director_latency_ms {lastLatency}
        sodor_director_spend_usd {budget.Director:F9}
        sodor_commentary_spend_usd {budget.Commentary:F9}
        sodor_tts_spend_usd {budget.Tts:F9}

        """);

    public WorldService(IConfiguration config, Studio studio, Ledger ledger, INarrator brain)
    {
        this.studio = studio;
        this.ledger = ledger;
        director = new(brain, ledger, studio);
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
            director.History.Observe(e);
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
        booth.Observe(now, watching, state.Events);
        if (!watching) StopProduction();
        else session ??= new();
        var current = director.Poll(state, now, session?.Token, now < holdUntil, booth.Energy,
            director.History.Recent, preRoll: now >= holdUntil - 5);
        if (current != plan)
        {
            plan = current;
            if (current.Source == "ai") aiDecisions++;
            else if (current.Source == "rules-repair") repairs++;
            else fallbacks++;
            lastLatency = current.LatencyMs;
            log.Enqueue(current);
            if (log.Count > 20) log.TryDequeue(out _);
            Console.WriteLine($"Narrator {JsonSerializer.Serialize(current, Protocol.Json)}");
            var bytes = Protocol.Encode("broadcast", sim.Ticks, current);
            foreach (var box in clients.Values.Where(b => b.Watching)) box.Publish(bytes, false);
        }
        if (session != null && director.ConsumeCue() is { Lines.Length: > 0 } d)
        {
            director.History.Remember(d.Lines);
            exchanges++;
            scripted += d.Lines.Length;
            holdUntil = now + 3;
            foreach (var line in director.Clips) Air(line with { Exchange = current.Sequence });
            booth.Finish(now, holdUntil - now);
        }
        else if (session != null && now >= holdUntil && !director.AwaitingDirection && director.Offline
            && booth.Poll(now, true, []) is Cue cue)
        {
            var text = Booth.Offline(cue, state.Vehicles.First(v => v.Id == current.Slots[0].Target));
            holdUntil = now;
            Air(new(0, cue.Speaker, text, null, Math.Max(3, text.Length / 14d), cue.Priority));
            booth.Finish(now, holdUntil - now);
        }
        return new(sim.Ticks, sim.Time, Protocol.Encode("snapshot", sim.Ticks, state));
    }

    void Air(Commentary prepared)
    {
        var line = prepared with { Sequence = ++sequence };
        if (line.AudioUrl != null) spoken++;
        holdUntil += line.Duration + line.GapMs / 1000d;
        var bytes = Protocol.Encode("commentary", sim.Ticks, line);
        foreach (var box in clients.Values.Where(b => b.Watching)) box.Publish(bytes, false);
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
