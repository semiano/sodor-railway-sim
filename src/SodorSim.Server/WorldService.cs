using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.WebSockets;
using System.Threading.Channels;
using SodorSim.Core;

namespace SodorSim.Server;

public record Settings(double? TimeScale, bool? Paused);
public record Frame(long Tick, double SimTime, byte[] Bytes);

public sealed class WorldService : BackgroundService
{
    readonly Simulation sim = new(new Railway());
    readonly ConcurrentDictionary<Guid, Outbox> clients = new();
    readonly SemaphoreSlim slots;
    readonly double interval;
    double rate;
    volatile bool paused;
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

    public WorldService(IConfiguration config)
    {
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
        if (settings.TimeScale.HasValue) Volatile.Write(ref rate, settings.TimeScale.Value);
        if (settings.Paused.HasValue) paused = settings.Paused.Value;
    }
    double Scale => paused ? 0 : Volatile.Read(ref rate);
    Frame Capture() => new(sim.Ticks, sim.Time, Protocol.Encode("snapshot", sim.Ticks, Snapshot.Capture(sim, Scale)));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(10));
        long previous = Stopwatch.GetTimestamp();
        double debt = 0, broadcast = 0;
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            long now = Stopwatch.GetTimestamp();
            double elapsed = Stopwatch.GetElapsedTime(previous, now).TotalSeconds;
            previous = now;
            debt += elapsed * Scale;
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
            Interlocked.Exchange(ref heartbeat, now);
            broadcast += elapsed;
            if (broadcast < interval) continue;
            broadcast %= interval;
            latest = Capture();
            foreach (var box in clients.Values) box.Publish(latest.Bytes, true);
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
            var reader = Receive(socket, stop.Token);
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
    static async Task Receive(WebSocket socket, CancellationToken stop)
    {
        var buffer = new byte[1024];
        while ((await socket.ReceiveAsync(buffer, stop)).MessageType != WebSocketMessageType.Close) { }
    }
}

// Only the socket writer awaits I/O. Events and replaceable snapshots have separate budgets.
sealed class Outbox
{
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
