using Godot;
using SodorSim.Core;
using System.Diagnostics;
using System.Text.Json;

namespace Branchworks;

interface IWorldSource : IDisposable
{
    Railway? Data { get; }
    Snapshot? State { get; }
    string Status { get; }
    void Advance(double delta, double rate);
}

sealed class EmbeddedWorldSource(Railway data) : IWorldSource
{
    readonly Simulation sim = new(data);
    public Railway Data => data;
    public Snapshot? State { get; private set; }
    public string Status => "STANDALONE";
    public void Advance(double delta, double rate)
    {
        long before = sim.Ticks;
        sim.Advance(delta, rate);
        if (before != sim.Ticks || State == null) State = Snapshot.Capture(sim, rate);
    }
    public void Dispose() { }
}

sealed class RemoteWorldSource(string root, string address) : IWorldSource
{
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly List<(double At, Snapshot State)> samples = [];
    WebSocketPeer? peer;
    double retryAt, backoff = .5, lastPacket;
    int received;
    string? map;
    public Railway? Data { get; private set; }
    public Snapshot? State { get; private set; }
    public string Status { get; private set; } = "REMOTE · CONNECTING";

    public void Advance(double delta, double rate)
    {
        double now = clock.Elapsed.TotalSeconds;
        if (peer == null)
        {
            if (now < retryAt) return;
            peer = new WebSocketPeer { InboundBufferSize = 1024 * 1024 };
            lastPacket = now;
            // Compose publishes IPv4 loopback only. Godot may otherwise try ::1 exclusively.
            var url = Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == "ws" && uri.Host == "localhost"
                ? new UriBuilder(uri) { Host = "127.0.0.1" }.Uri.AbsoluteUri : address;
            if (peer.ConnectToUrl(url) != Error.Ok) { Retry(now); return; }
        }
        peer.Poll();
        if (peer.GetReadyState() == WebSocketPeer.State.Closed || now - lastPacket > 10)
        {
            Retry(now);
            return;
        }
        while (peer.GetAvailablePacketCount() > 0)
        {
            lastPacket = now;
            try
            {
                var packet = JsonSerializer.Deserialize<Envelope<JsonElement>>(peer.GetPacket(), Protocol.Json);
                if (packet == null || packet.V != Protocol.Version) { Retry(now); return; }
                if (packet.Type == "world")
                {
                    string description = packet.Data.GetRawText();
                    if (map != null && map != description)
                    {
                        Dispose();
                        retryAt = double.PositiveInfinity;
                        Status = "REMOTE · MAP CHANGED · RESTART";
                        return;
                    }
                    Data ??= new Railway(root, world: packet.Data.Deserialize<World>(Protocol.Json)!);
                    map = description;
                }
                if (packet.Type != "snapshot" || Data == null) continue;
                var state = packet.Data.Deserialize<Snapshot>(Protocol.Json)!;
                samples.Add((now, state));
                if (samples.Count > 16) samples.RemoveAt(0);
                backoff = .5;
                Status = "REMOTE · CONNECTED";
                if (++received is 1 or 3) GD.Print($"Remote connected: snapshot {received}, tick {packet.Tick}");
            }
            catch (JsonException) { Retry(now); return; }
        }
        if (samples.Count == 0) return;
        double at = now - .15;
        while (samples.Count > 1 && samples[1].At <= at) samples.RemoveAt(0);
        var a = samples[0];
        if (samples.Count == 1 || at <= a.At) { State = a.State; return; }
        var b = samples[1];
        double t = (at - a.At) / (b.At - a.At);
        double Mix(double x, double y) => x + (y - x) * t;
        State = a.State with
        {
            SimTime = Mix(a.State.SimTime, b.State.SimTime),
            WheelTravel = Mix(a.State.WheelTravel, b.State.WheelTravel),
            Vehicles = a.State.Vehicles.Select(v =>
            {
                var end = b.State.Vehicles.First(u => u.Id == v.Id);
                return v with
                {
                    Position = Point.Mix(v.Position, end.Position, t),
                    WheelTravel = Mix(v.WheelTravel, end.WheelTravel),
                    Heading = v.Heading + Math.IEEERemainder(end.Heading - v.Heading, Math.Tau) * t,
                    Grade = Mix(v.Grade, end.Grade), Speed = Mix(v.Speed, end.Speed)
                };
            }).ToArray()
        };
    }
    void Retry(double now)
    {
        Dispose();
        samples.Clear();
        received = 0;
        retryAt = now + backoff;
        backoff = Math.Min(15, backoff * 2);
        Status = "REMOTE · RETRYING";
    }
    public void Dispose()
    {
        peer?.Close();
        peer?.Dispose();
        peer = null;
    }
}
