namespace SodorSim.Core;

public record Slot(string Target, string Shot, string Reason);
public record Broadcast(long Sequence, string Layout, Slot[] Slots, string Transition,
    string Source = "rules-fallback", string Rationale = "", int LatencyMs = 0, decimal CostUsd = 0,
    string? RuleLeader = null, string Tone = "Natural sound");
public record Candidate(string Id, double Score, double Rank, string Reason, double Wait);
public record Commentary(long Sequence, string Speaker, string Text, string? AudioUrl, double Duration, int Priority,
    int GapMs = 0, long Exchange = 0);
public record Cue(string Speaker, int Words, int Priority);

public static class RailwayLanguage
{
    public static string Place(string id) => id.Replace("Bus", "").Replace("GoodsYard","Goods Yard")
        .Replace("StoneDepot","Stone Depot").Replace("MainLine","Main Line")
        .Replace("Shed"," Shed").Replace("MillGate","Mill Gate").Replace("FieldGate","Field Gate");
}

public sealed class Director
{
    public static readonly string[] Shots = ["Three-quarter", "Chase", "Trackside", "Overhead", "Cab-side", "Lineside pan"];
    readonly Dictionary<string, double> lastLead = [];
    double cut;
    long sequence;
    public Broadcast? Plan { get; private set; }

    public static int Heat(string kind) => kind switch
    {
        "race" or "bump" or "low" or "denial" or "recovery" => 10,
        "coupling" or "scheme" or "refuel" => 8,
        "departure" or "drop" or "stop" => 6,
        _ => 0
    };

    public static string Layout(params double[] scores)
    {
        var hot = scores.Where(s => s >= 4).OrderDescending().ToArray();
        return hot.Length switch
        {
            >= 3 => "quad",
            2 => hot[0] - hot[1] <= 2 ? "split" : "pip",
            _ => "single"
        };
    }

    public double Age(double now) => now - cut;

    public Candidate[] Rank(Snapshot frame, double now)
    {
        return frame.Vehicles.Where(v => v.Id == v.Consist).Select(v =>
        {
            var (score, reason) = v.Duty?.Action switch
            {
                "couple" => (5d, "collecting wagons"),
                "drop" when v.Speed < 1 => (4d, "unloading"),
                "refuel" => (6d, "service call"),
                _ => (0d, v.Duty?.Name ?? "changing duties")
            };
            if (frame.Crossings.Any(c => c.Owner == v.Id)) (score, reason) = (7, "level crossing");
            foreach (var e in frame.Events.Where(e => e.Text.Contains(v.Name)))
            {
                double heat = Heat(e.Kind) - Math.Max(0, frame.SimTime - e.Tick * Simulation.Dt) * .45;
                if (heat > score) (score, reason) = (heat, e.Kind);
            }
            double wait = now - lastLead.GetValueOrDefault(v.Id, now);
            if (!lastLead.ContainsKey(v.Id)) lastLead[v.Id] = now;
            double rank = score + wait / 7 - (Plan?.Slots[0].Target == v.Id ? 6 : 0);
            return new Candidate(v.Id, score, rank, reason, wait);
        }).OrderByDescending(x => x.Rank).ToArray();
    }

    public Broadcast Take(double now, string layout, Slot[] slots, string source, string rationale,
        int latencyMs, decimal costUsd, string ruleLeader, string tone = "Natural sound")
    {
        lastLead[slots[0].Target] = cut = now;
        return Plan = new(++sequence, layout, slots, Plan?.Layout == layout ? "cut" : "dissolve",
            source, rationale, latencyMs, costUsd, ruleLeader, tone);
    }

    public Broadcast Direct(Snapshot frame, double now, string reason = "Standalone",
        bool force = false, int latencyMs = 0, decimal costUsd = 0, string? lockedLayout = null)
    {
        double age = Age(now);
        if (!force && Plan != null && age < 10) return Plan;
        var ranked = Rank(frame, now);
        string layout = lockedLayout ?? Layout(ranked.Select(x => x.Score).ToArray());
        if (!force && Plan != null && age < 15 && ranked.Max(x => x.Score) < 8 &&
            (Plan.Layout == layout || ranked.Max(x => x.Score) < 5)) return Plan;
        int count = layout switch { "quad" => 4, "single" => 1, _ => 2 };
        var slots = ranked.OrderByDescending(x => x.Wait >= 85).ThenByDescending(x => count > 1 && x.Score >= 4).Take(count)
            .Select((x, i) => new Slot(x.Id, Shots[(sequence + i) % Shots.Length], x.Reason)).ToArray();
        return Take(now, layout, slots, "rules-fallback", $"{reason}: {slots[0].Reason}",
            latencyMs, costUsd, ranked[0].Id);
    }
}

public sealed class Booth
{
    static readonly string[] rotation = ["fat_controller", "thin_controller", "narrator"];
    int turn;
    long lastTick = -1;
    double updated, end, next, quiet, urgentUntil = -1;
    bool active;
    public double Energy { get; private set; }
    public void Observe(double now, bool watching, IEnumerable<RailEvent> events)
    {
        Energy = Math.Max(0, Energy - (now - updated) / 30);
        updated = now;
        if (!watching) { active = false; Energy = 0; return; }
        if (!active) { active = true; Energy = .75; next = now; }
        int heat = 0;
        long latest = lastTick;
        foreach (var e in events.Where(e => e.Tick > lastTick))
        {
            latest = Math.Max(latest, e.Tick);
            heat = Math.Max(heat, Director.Heat(e.Kind));
        }
        lastTick = latest;
        if (heat >= 10) urgentUntil = now + 12;
        if (now >= quiet || heat >= 10) Energy = Math.Min(1, Energy + heat / 12d);
    }
    public Cue? Poll(double now, bool watching, IEnumerable<RailEvent> events)
    {
        Observe(now, watching, events);
        if (!watching) return null;
        bool urgent = now <= urgentUntil;
        if (now < end || !urgent && (now < next || Energy < .08)) return null;
        urgentUntil = -1;
        return new(rotation[turn++ % rotation.Length], Energy > .6 ? 20 : 10, urgent ? 2 : 1);
    }
    public void Finish(double now, double duration)
    {
        end = now + duration + .6;
        next = end + 1 + 9 * (1 - Energy);
        if (turn % 3 == 0) { quiet = end + 13; next = quiet; Energy *= .28; }
    }
    public static string Offline(Cue cue, VehicleState lead)
    {
        var place = RailwayLanguage.Place(lead.Duty?.Target ?? "the next stop");
        string situation = lead.Duty?.Action switch
        {
            "couple" => $"{lead.Name} has wagons to collect at {place}",
            "drop" => $"{lead.Name} has a delivery for {place}",
            "refuel" => $"{lead.Name} needs a little attention at {place}",
            "clear" => $"{lead.Name} is clearing the way at {place}",
            _ when lead.Speed > .01 => $"{lead.Name} is making for {place}",
            _ => $"{lead.Name} has a moment to rest"
        };
        string goal = cue.Speaker switch
        {
            "fat_controller" => "I like to see a steady hand.",
            "thin_controller" => "Not a moment for a long tea break!",
            _ => "The rails gleam ahead."
        };
        return new LocalConversation().Say(new("", "broadcast", goal, "original"), situation).Result;
    }
}
