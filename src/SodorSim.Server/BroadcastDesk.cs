using System.Diagnostics;
using SodorSim.Core;

namespace SodorSim.Server;

// Owned by the world writer. Workers see a frozen report, never the simulation or booth.
public sealed class BroadcastDesk(INarrator brain, Ledger ledger, Studio? studio = null)
{
    readonly Director director = new();
    readonly Dictionary<string, double> off = [], on = [];
    readonly Queue<(double At, string[] Ids)> airtime = new();
    readonly Queue<string> layouts = new();
    readonly HashSet<GateState> gates = [];
    long lastEvent = -1;
    bool active, highlight, urgent, opening;
    double lastSample = -1, lastLayout = -100, lastRequest = -100, requested, requestSim;
    string leader = "";
    Subject[] castAtRequest = [];
    string[] statsAtRequest = [];
    Task<(BrainResult Answer, int Ms)>? pending;
    Task<Commentary[]>? audio;
    (BrainResult Answer, int Ms) ready;
    public Commentary[] Clips { get; private set; } = [];
    public BoothMemory History { get; } = new();
    public int Rejections { get; private set; }
    public int Prepared { get; private set; }
    public int Hits { get; private set; }
    public bool Offline { get; private set; }
    public Direction? Cue { get; private set; }
    public bool AwaitingDirection => pending != null || audio != null || opening;
    public Broadcast? Plan => director.Plan;
    public void Suspend()
    {
        pending = null;
        audio = null;
        Clips = [];
        Cue = null;
    }

    static bool Visible(VehicleState vehicle) => vehicle.Id == vehicle.Consist;
    static string Layout(string name) => name == "split" ? "split2" : name;
    string? Overdue(double now, int seconds) => off.Where(p => now - p.Value >= seconds)
        .OrderBy(p => p.Value).Select(p => p.Key).FirstOrDefault();

    void Observe(Snapshot frame, double now)
    {
        var ids = Plan!.Slots.Select(s => s.Target).ToArray();
        foreach (var v in frame.Vehicles.Where(Visible))
        {
            if (ids.Contains(v.Id)) { off.Remove(v.Id); on.TryAdd(v.Id, now); }
            else { on.Remove(v.Id); off.TryAdd(v.Id, now); }
        }
        if (now - lastSample >= 1)
        {
            lastSample = now;
            airtime.Enqueue((now, ids));
            while (airtime.TryPeek(out var sample) && now - sample.At >= 180) airtime.Dequeue();
        }
        foreach (var e in frame.Events)
        {
            if (e.Tick <= lastEvent || frame.SimTime - e.Tick * Simulation.Dt >= 15) continue;
            highlight |= Director.Heat(e.Kind) > 0;
            urgent |= Director.Heat(e.Kind) >= 10;
        }
        if (frame.Events.Length != 0) lastEvent = frame.Events[^1].Tick;
        highlight |= frame.Crossings.Any(c => c.Owner != null && !gates.Contains(c));
        gates.Clear();
        gates.UnionWith(frame.Crossings);
    }

    Situation Report(Snapshot frame, double now, IEnumerable<string> memory)
    {
        var ranked = director.Rank(frame, now);
        leader = ranked[0].Id;
        var cast = frame.Vehicles.Where(Visible).Select(v => new Subject(v.Id, v.Duty?.Name, v.Duty?.Action,
            v.Duty?.Target, v.Edge, (int)v.Position.X, Math.Round(v.Direction * v.Speed, 1),
            airtime.Count(s => s.Ids.Contains(v.Id)), (int)(now - off.GetValueOrDefault(v.Id, now)),
            (int)(now - on.GetValueOrDefault(v.Id, now)))).ToArray();
        castAtRequest = cast;
        statsAtRequest = History.Stats((long)(frame.SimTime / Simulation.Dt));
        return new(TimeSpan.FromSeconds(28800 + frame.SimTime).ToString(@"hh\:mm\:ss"), Layout(Plan!.Layout),
            Plan.Slots.Select(s => new Pane(s.Target, s.Shot)).ToArray(), (int)director.Age(now),
            now - lastLayout < 9, Overdue(now, 70), cast,
            ranked.Select(c => new Hint(c.Id, c.Reason, Math.Round(c.Score, 1), Math.Round(c.Rank, 1))).ToArray(),
            frame.Events.Where(e => Director.Heat(e.Kind) > 0 && frame.SimTime - e.Tick * Simulation.Dt < 20)
                .TakeLast(6).Select(e => e.Text).ToArray(),
            frame.Crossings.Where(c => c.Owner != null).Select(c => $"{c.Id}: {c.Owner}").ToArray(),
            memory.TakeLast(10).ToArray(), layouts.ToArray(), statsAtRequest);
    }

    static async Task<(BrainResult, int)> Request(INarrator brain, Situation report, CancellationToken session)
    {
        var timer = Stopwatch.StartNew();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(session);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        BrainResult result;
        try { result = await brain.Decide(report, timeout.Token); }
        catch (Exception) { result = new(null, 0, "Provider error"); }
        if (timeout.IsCancellationRequested) result = new(null, result.CostUsd, "Timeout");
        return (result, (int)timer.ElapsedMilliseconds);
    }

    static bool Clean(string? text, int limit) => !string.IsNullOrWhiteSpace(text) &&
        text.Length <= limit && !text.Any(char.IsControl);

    public static bool Valid(Direction d, Snapshot frame)
    {
        int count = d.Layout switch { "single" => 1, "pip" or "split2" => 2, "quad" => 4, _ => -1 };
        return d.Panes?.Length == count && d.Panes.All(p => p != null && Director.Shots.Contains(p.Shot)
            && frame.Vehicles.Any(v => Visible(v) && v.Id == p.Target))
            && d.Panes.DistinctBy(p => p.Target).Count() == count
            && Clean(d.Rationale, 200) && Clean(d.Angle, 160) && Clean(d.Tone, 70)
            && d.Lines is { Length: 0 or >= 2 and <= 6 }
            && d.Lines.Select((l,i) => l != null && Clean(l.Text, 155) && Clean(l.Delivery, 110)
                && l.Speaker is "fat_controller" or "thin_controller" or "narrator"
                && (i == 0 ? l.GapMs == 0 : l.GapMs is >= 40 and <= 100 or >= 150 and <= 400
                    && l.Speaker != d.Lines[i-1].Speaker)
                && (l.Speaker != "narrator" || i == 0 || i == d.Lines.Length-1)).All(ok => ok)
            && (d.Lines.Length == 0 || d.Lines.Any(l => l.Speaker == "fat_controller")
                && d.Lines.Any(l => l.Speaker == "thin_controller"));
    }

    async Task<Commentary[]> Prepare(Direction d, CancellationToken session)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(session);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        return await Task.WhenAll(d.Lines.Select(async line =>
        {
            var clip = await studio!.Speak(studio.Roles[line.Speaker], line.Text, timeout.Token,
                tone: d.Tone, delivery: line.Delivery);
            return new Commentary(0, line.Speaker, line.Text, clip == null ? null : $"/api/audio/{clip.Value.Id}.mp3",
                clip?.Bytes.Length / 16000d ?? Math.Max(2, line.Text.Length / 14d), 1, line.GapMs);
        }));
    }

    Broadcast Apply(Snapshot frame, double now, BrainResult result, int ms)
    {
        var current = Plan!;
        bool locked = now - lastLayout < 9;
        Cue = null;
        Offline = result.Choice == null && result.Failure is not ("Stale exchange" or "Stale direction");
        if (result.Choice is not Direction d || !Valid(d, frame))
            return director.Direct(frame, now, result.Failure ?? "Invalid AI direction", true, ms, result.CostUsd,
                locked ? current.Layout : null);
        string layout = d.Layout == "split2" ? "split" : d.Layout;
        var slots = d.Panes.Select((p, i) => new Slot(p.Target, p.Shot, i == 0 ? d.Angle : "Supporting view")).ToArray();
        string? repair = null;
        if (locked && current.Layout != layout)
        {
            repair = "Layout hold";
            layout = current.Layout;
            slots = slots.Concat(current.Slots).DistinctBy(s => s.Target).Take(current.Slots.Length).ToArray();
        }
        if (Overdue(now, 85) is string id && !slots.Any(s => s.Target == id))
        {
            repair = $"Airtime due for {id}";
            slots[^1] = new(id, Director.Shots[0], repair);
        }
        if (repair == null) Cue = d;
        return director.Take(now, layout, slots, repair == null ? "ai" : "rules-repair",
            repair == null ? d.Rationale : $"{repair}. {d.Rationale}", ms, result.CostUsd, leader,
            repair == null ? d.Tone : "Natural sound");
    }

    public Direction? ConsumeCue()
    {
        var cue = Cue;
        Cue = null;
        return cue;
    }

    public Broadcast Poll(Snapshot frame, double now, CancellationToken? session, bool speaking,
        double energy, IEnumerable<string> memory, bool preRoll = false)
    {
        var before = Plan;
        var after = Update(frame, now, session, speaking, energy, memory, preRoll);
        if (before?.Layout != after.Layout && before != null) lastLayout = now;
        if (active && before != after)
        {
            layouts.Enqueue(Layout(after.Layout));
            if (layouts.Count > 5) layouts.Dequeue();
        }
        return after;
    }

    Broadcast Update(Snapshot frame, double now, CancellationToken? session, bool speaking,
        double energy, IEnumerable<string> memory, bool preRoll)
    {
        if (session == null || session.Value.IsCancellationRequested)
        {
            if (active)
            {
                Suspend();
                off.Clear(); on.Clear(); airtime.Clear(); gates.Clear(); layouts.Clear();
                active = opening = highlight = urgent = false;
            }
            return director.Direct(frame, now, "No active audience");
        }
        if (Plan == null) director.Direct(frame, now, "Opening shot");
        if (!active) { active = opening = true; lastRequest = -100; }
        Observe(frame, now);
        bool stale = now - requested > 12 || frame.SimTime - requestSim > 12 || urgent;
        if (audio != null)
        {
            if (speaking || !audio.IsCompleted && !stale) return Plan!;
            Clips = audio.IsCompletedSuccessfully ? audio.Result : [];
            audio = null;
            var focus = ready.Answer.Choice!.Panes[0].Target;
            var before = castAtRequest.First(s => s.Id == focus);
            var duty = frame.Vehicles.FirstOrDefault(v => v.Id == focus)?.Duty;
            stale |= before.Job != duty?.Name || before.Destination != duty?.Target;
            var result = Apply(frame, now, stale || Clips.Length == 0 ?
                new(null, ready.Answer.CostUsd, "Stale exchange") : ready.Answer, ready.Ms);
            if (Cue != null && Clips.All(c => c.AudioUrl != null)) Hits++;
            return result;
        }
        if (pending != null)
        {
            double deadline = studio == null ? 4.25 : 8.25;
            if (!pending.IsCompleted && now - requested < deadline) return Plan!;
            var (answer, ms) = pending.IsCompletedSuccessfully ? pending.Result :
                (new BrainResult(null, 0, "Timeout"), (int)((now - requested) * 1000));
            if (answer.Choice != null && (now - requested > deadline || stale))
                answer = new(null, answer.CostUsd, "Stale direction");
            if (answer.Choice is { Lines.Length: > 0 } d && Valid(d, frame))
            {
                if (d.Lines.Any(l => BoothMemory.UnverifiedCount(l.Text, statsAtRequest)))
                    answer = answer with { Choice = d with
                    {
                        Lines = [], Angle = "Natural sound", Rationale = "Withheld unverified statistic."
                    }};
                else if (BoothMemory.Repeats(memory, d.Lines))
                {
                    if (speaking) return Plan!;
                    Rejections++;
                    answer = answer with { Choice = d with { Lines = [] } };
                }
                else if (studio != null)
                {
                    pending = null;
                    Prepared++;
                    ready = (answer, ms);
                    audio = Task.Run(() => Prepare(d, session.Value), session.Value);
                    return Plan!;
                }
            }
            if (speaking) return Plan!;
            pending = null;
            return Apply(frame, now, answer, ms);
        }
        if (speaking && !preRoll) return Plan!;
        double age = director.Age(now);
        if (!brain.Enabled)
        {
            Offline = true;
            opening = false;
            return speaking ? Plan! : director.Direct(frame, now, "No key");
        }
        if (!opening && age < (urgent ? 2.5 : 5)) return Plan!;
        var budget = ledger.Read();
        if (budget.Reached || budget.Spent >= Ledger.Limit - Ledger.VoiceReserve)
        {
            Offline = true;
            opening = false;
            Cue = null;
            return speaking ? Plan! : director.Direct(frame, now, budget.Reached ? "Budget reached" : "Voice reserve");
        }
        if (age < (urgent ? 2.5 : 5)) return Plan!;
        if (!opening && !highlight && age < (energy > .08 ? 22 : 28) && Overdue(now, 85) == null) return Plan!;
        double interval = budget.Spent switch { >= 2.4m => 45, >= 1.5m => 20, _ => 8 };
        if (now - lastRequest < (urgent ? Math.Min(4, interval) : interval))
        {
            if (speaking || age < 28 && Overdue(now, 85) == null) return Plan!;
            Cue = null;
            return director.Direct(frame, now, "Budget pacing", true);
        }
        var scene = Report(frame, now, memory);
        opening = highlight = urgent = false;
        requested = lastRequest = now;
        requestSim = frame.SimTime;
        pending = Task.Run(() => Request(brain, scene, session.Value), session.Value);
        return Plan!;
    }
}
