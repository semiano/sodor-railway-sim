namespace SodorSim.Core;

public record Arrival(string Station, double Time, int Due);
public record Vehicle(Stock Stock, Pose Pose, bool Moving, string Edge = "", double Offset = 0);
public record RailEvent(string Kind, string Text);

public sealed class Simulation
{
    public const double Dt = .05;
    public Railway Data { get; }
    public EngineAgent Agent { get; }
    public Dispatcher Dispatcher { get; } = new();
    public MessageBus Bus { get; } = new();
    public Consist Train { get; }
    public SteamPlant Steam { get; }
    public Controls Crew { get; private set; }
    public long Ticks { get; private set; }
    public double Time => Ticks * Dt;
    public double Distance { get; private set; }
    public double WheelTravel { get; private set; }
    public List<Arrival> Stops { get; } = [];
    public long StopCount { get; private set; }
    public int Cycles { get; private set; }
    public event Action<RailEvent>? Event;
    public Step? Current => Data.Schedule.Steps.ElementAtOrDefault(Agent.Index);
    public int Due => (Current?.Due ?? 0) + Cycles * Data.Schedule.CycleSeconds;
    public bool Finished => Current == null || stabled;
    public Pose EnginePose => path.Sample(Distance);
    public int Direction { get; private set; } = 1;
    static Vehicle At(Stock stock, RailPath path, double s, bool coupled)
    {
        var (edge, offset) = path.Locate(s);
        return new(stock, edge.Sample(offset), coupled, edge.Block, offset);
    }
    public IEnumerable<Vehicle> Vehicles => parked.Values.Select(p => At(p.Stock, p.Path, p.S, false))
        .Concat(Train.Offsets().Select(o => At(o.vehicle, path, Distance + o.offset, true)));
    readonly Dictionary<string, (Stock Stock, RailPath Path, double S)> parked = new();
    readonly Stock engine;
    readonly IConversationProvider coachSpeech = new LocalConversation();
    RailPath path;
    int granted = -1;
    bool denied, stabled;
    string lastThought = "";
    double fraction;
    public Simulation(Railway data, int seed = 73)
    {
        Data = data;
        var plan = data.Schedule;
        engine = data.Roster[plan.Engine];
        Agent = new(engine, Bus, seed);
        Bus.Sent += m => Event?.Invoke(new("conversation", $"{m.From}: {m.Text}"));
        Steam = new(engine);
        Train = new(engine, plan.Coaches.Select(id => data.Roster[id]));
        path = data.Paths[plan.Steps[0].Path];
        Distance = path.At[plan.Steps[0].Target];
        var pickup = plan.Steps.Single(s => s.Action == "couple");
        var siding = data.Paths[pickup.Path];
        double start = siding.At[pickup.Target] + engine.Length / 2;
        foreach (string id in plan.Trucks)
        {
            var truck = data.Roster[id];
            parked.Add(id, (truck, siding, start + truck.Length / 2));
            start += truck.Length;
        }
        Bus.Send(new("Control", engine.Id, $"{string.Join(", ", Train.Vehicles.Select(v => v.Name))}: morning local, then the stone wagons"));
        Agent.Request(Dispatcher, Footprint());
        Dispatcher.Report(engine.Id, Footprint());
    }
    IEnumerable<string> Footprint()
    {
        foreach (var (v, p, s) in parked.Values)
            foreach (string b in p.Locks(s - v.Length / 2, s + v.Length / 2)) yield return b;
        foreach (var (v, offset) in Train.Offsets())
            foreach (string b in path.Locks(Distance + offset - v.Length / 2, Distance + offset + v.Length / 2)) yield return b;
    }
    public void Advance(double seconds, double rate = 1)
    {
        fraction += seconds * rate;
        while (fraction >= Dt) { Tick(); fraction -= Dt; }
    }
    public void Tick()
    {
        Ticks++;
        if (lastThought != Agent.Thought) Event?.Invoke(new("thought", lastThought = Agent.Thought));
        if (Current is not Step step || (Ticks - 1) * Dt < Agent.Release)
        {
            Idle();
            return;
        }
        var next = Data.Paths[step.Path];
        if (next != path)
        {
            string joint = Data.Schedule.Steps[Agent.Index == 0 ? ^1 : Agent.Index - 1].Target;
            if (Train.Speed != 0 || path.At[joint] != Distance) throw new InvalidOperationException("Disconnected path");
            Distance = next.At[joint];
            path = next;
        }
        double target = path.At[step.Target], remaining = Math.Abs(target - Distance);
        if (granted != Agent.Index)
        {
            Direction = target >= Distance ? 1 : -1;
            double coupled = Train.Vehicles.Skip(1).Sum(v => v.Length);
            double rear = engine.Length / 2 + (Train.Pushing ? 0 : coupled);
            double front = engine.Length / 2 + (Train.Pushing ? coupled : 0);
            var route = path.Locks(Math.Min(Distance, target) - rear, Math.Max(Distance, target) + front);
            if (!Agent.Request(Dispatcher, route.Concat(Footprint())))
            {
                if (!denied) Event?.Invoke(new("denial", $"Waiting for road to {step.Target}"));
                denied = true;
                Idle();
                return;
            }
            denied = stabled = false;
            Event?.Invoke(new("grant", $"Road clear to {step.Target}"));
            if (remaining > 0) Event?.Invoke(new("departure", $"{engine.Name} for {step.Target}"));
            granted = Agent.Index;
        }
        var pose = EnginePose;
        double limit = pose.Limit;
        foreach (var e in path.Between(Distance, target))
        {
            double ahead = Math.Max(0, Direction > 0 ? path.At[e.From] - Distance : Distance - path.At[e.To]);
            limit = Math.Min(limit, Math.Sqrt(e.Limit * e.Limit + .9 * ahead));
        }
        bool coupling = step.Action is "couple" or "recover" or "rejoin";
        if (coupling) limit = Math.Min(limit, Math.Sqrt(.2 + .75 * Math.Max(0, remaining - 6)));
        Crew = Agent.Plan(new(remaining, Train.Speed, limit, pose.Grade * Direction, Steam.Pressure / engine.Pressure,
            Steam.Water, Steam.Fire, true, coupling));
        double travel = Train.Advance(pose, Direction, Crew, Steam, Dt);
        WheelTravel += Direction * Math.Min(remaining, travel);
        Distance += Direction * Math.Min(remaining, travel);
        if (remaining <= travel)
        {
            if (Train.Speed > .65) throw new InvalidOperationException($"Overrun: {step.Target} {Train.Speed}");
            Distance = target;
            Train.Hold();
            Event?.Invoke(new(coupling ? "coupling" : step.Action, $"{engine.Name} · {step.Target}: {step.Action}"));
            if (step.Service) Steam.Refill();
            stabled = step.Action == "stable";
            switch (step.Action)
            {
                case "stop":
                    if (Train.Vehicles.Count > 1)
                    {
                        var coach = Train.Vehicles[1 + (int)(StopCount % (Train.Vehicles.Count - 1))];
                        string line = coachSpeech.Say(coach.Personality, step.Target).GetAwaiter().GetResult();
                        Bus.Send(new(coach.Name, engine.Id, line));
                    }
                    StopCount++;
                    if (Stops.Count >= 64) Stops.RemoveAt(0);
                    Stops.Add(new(step.Target, Time, Due));
                    break;
                case "drop":
                case "detach":
                    foreach (var (v, offset) in Train.Offsets().Skip(1)) parked.Add(v.Id, (v, path, Distance + offset));
                    Train.Uncouple();
                    break;
                case "couple":
                case "recover":
                case "rejoin":
                    bool front = step.Action != "rejoin";
                    var ids = front ? Data.Schedule.Trucks : Data.Schedule.Coaches;
                    int sign = front ? 1 : -1;
                    double end = Distance + sign * engine.Length / 2;
                    foreach (var id in ids)
                    {
                        var p = parked[id];
                        if (p.Path != path || Math.Abs(p.S - sign * p.Stock.Length / 2 - end) > .01) throw new InvalidOperationException("Coupler gap");
                        end += sign * p.Stock.Length;
                        parked.Remove(id);
                    }
                    Train.Couple(ids.Select(id => Data.Roster[id]), front);
                    break;
            }
            Agent.Arrive(step with { Due = Due }, Time);
            if (Current == null && Data.Schedule.CycleSeconds > 0)
            {
                Cycles++;
                Agent.Restart();
                granted = -1;
            }
        }
        Dispatcher.Report(engine.Id, Footprint());
    }
    void Idle()
    {
        Crew = Agent.Plan(new(0, 0, 0, 0, Steam.Pressure / engine.Pressure, Steam.Water, Steam.Fire, false, false));
        Steam.Advance(Crew, 0, Dt);
    }
}
