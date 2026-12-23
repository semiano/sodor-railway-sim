using Godot;
using SodorSim.Core;
using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;

namespace Branchworks;

interface IWorldSource : IDisposable
{
    Railway? Data { get; }
    Snapshot? State { get; }
    string Status { get; }
    bool Watching { get; set; }
    Broadcast? Plan { get; }
    Queue<Commentary> Lines { get; }
    Uri? AudioBase { get; }
    Task<bool> SetPaused(bool paused);
    void Advance(double delta, double rate);
}

sealed class EmbeddedWorldSource(Railway data) : IWorldSource
{
    readonly Simulation sim = new(data);
    public Railway Data => data;
    public Snapshot? State { get; private set; }
    public string Status => "STANDALONE";
    readonly Director director = new();
    readonly Booth booth = new();
    double elapsed;
    long sequence;
    public bool Watching { get; set; } = true;
    public Broadcast? Plan => director.Plan;
    public Queue<Commentary> Lines { get; } = new();
    public Uri? AudioBase => null;
    double scale = 1;
    public Task<bool> SetPaused(bool paused)
    {
        Lines.Clear();
        State = Snapshot.Capture(sim, paused ? 0 : scale);
        return Task.FromResult(true);
    }
    public void Advance(double delta, double rate)
    {
        if (State?.Paused == true) return;
        scale = rate;
        long before = sim.Ticks;
        sim.Advance(delta, rate);
        if (before != sim.Ticks || State == null) State = Snapshot.Capture(sim, rate);
        elapsed += delta;
        var plan = director.Direct(State, elapsed);
        var lead = State.Vehicles.First(v => v.Id == plan.Slots[0].Target);
        if (booth.Poll(elapsed, Watching, State.Events.Where(e => e.Text.Contains(lead.Name))) is Cue cue)
        {
            var text = Booth.Offline(cue, lead);
            Lines.Enqueue(new(++sequence, cue.Speaker, text, null, text.Length / 14d, cue.Priority));
            booth.Finish(elapsed, text.Length / 14d);
        }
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
    public bool Watching { get; set; } = true;
    public Broadcast? Plan { get; private set; }
    public Queue<Commentary> Lines { get; } = new();
    public Uri? AudioBase { get; } = new UriBuilder(address) { Scheme = address.StartsWith("wss:") ? "https" : "http" }.Uri;
    bool subscribed;
    long sequence;
    static readonly System.Net.Http.HttpClient control = new(new System.Net.Http.HttpClientHandler
        { AllowAutoRedirect = false, UseProxy = false }) { Timeout = TimeSpan.FromSeconds(4) };

    public async Task<bool> SetPaused(bool paused)
    {
        if (peer?.GetReadyState() != WebSocketPeer.State.Open || AudioBase == null) return false;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(AudioBase, "/api/pause"))
                { Content = JsonContent.Create(new { paused }) };
            var token = System.Environment.GetEnvironmentVariable("SODOR_ADMIN_TOKEN");
            if (AudioBase.IsLoopback && !string.IsNullOrWhiteSpace(token))
                request.Headers.Authorization = new("Bearer", token);
            using var response = await control.SendAsync(request);
            return response.IsSuccessStatusCode;
        }
        catch (Exception) { return false; }
    }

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
        if (peer.GetReadyState() == WebSocketPeer.State.Open && subscribed != Watching)
        {
            if (peer.SendText(Watching ? "broadcast" : "free") == Error.Ok) subscribed = Watching;
            GD.Print($"Broadcast subscription: {subscribed}");
        }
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
                if (packet.Type == "broadcast") Plan = packet.Data.Deserialize<Broadcast>(Protocol.Json);
                if (packet.Type == "commentary" && Watching &&
                    packet.Data.Deserialize<Commentary>(Protocol.Json) is Commentary line && line.Sequence > sequence)
                {
                    sequence = line.Sequence;
                    if (Lines.Count >= 6) Lines.Dequeue();
                    Lines.Enqueue(line);
                }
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
                if (state.Paused || samples.Count > 0 && samples[^1].State.Paused)
                {
                    samples.Clear();
                    Lines.Clear();
                }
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
        subscribed = false;
        sequence = 0;
        Lines.Clear();
        Plan = null;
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
