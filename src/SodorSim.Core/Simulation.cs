namespace SodorSim.Core;

public record Arrival(string Station, double Time, int Due);
public record Vehicle(Stock Stock, Pose Pose, bool Moving, string Edge, double Offset);
public record RailEvent(string Kind, string Text, long Tick = 0);

public sealed class Simulation
{
    public const double Dt = .05;
    public Railway Data { get; }
    public Dispatcher Dispatcher { get; } = new();
    public MessageBus Bus { get; } = new();
    public Working[] Fleet { get; }
    public JobBoard Board { get; }
    public Working Local => Fleet[0];
    public EngineAgent Agent => Local.Agent;
    public Consist Train => Local.Train;
    public SteamPlant Steam => Local.Steam!;
    public Pose EnginePose => Local.Pose;
    public long Ticks { get; private set; }
    public double Time => Ticks * Dt;
    public List<Arrival> Stops { get; } = [];
    public long StopCount { get; private set; }
    public Queue<RailEvent> Events { get; } = [];
    public event Action<RailEvent>? Event;
    public IEnumerable<Vehicle> Vehicles => Fleet.SelectMany(e => e.Vehicles);
    double fraction, lastRace = -300;
    public Simulation(Railway data, int seed = 73)
    {
        Data = data;
        Dispatcher.Recovery += text => Log("recovery", text);
        Bus.Sent += m => { if (m.To != "sir_topham_hatt") Log("conversation", $"{m.From}: {m.Text}"); };
        Fleet = data.Schedule.Districts.Select((d, i) => new Working(this, d, seed + i)).ToArray();
        Board = new(this);
        Board.Post();
    }
    internal void Log(string kind, string text)
    {
        if (Events.Count == 64) Events.Dequeue();
        var item = new RailEvent(kind, text, Ticks);
        Events.Enqueue(item);
        Event?.Invoke(item);
    }
    internal void Stop(string station)
    {
        var coach = Train.Vehicles[1 + (int)(StopCount++ % (Train.Vehicles.Count - 1))];
        string line = new LocalConversation().Say(coach.Personality, station).GetAwaiter().GetResult();
        Bus.Send(new(coach.Name, Local.Stock.Id, line));
        if (Stops.Count == 64) Stops.RemoveAt(0);
        Stops.Add(new(station, Time, 0));
    }
    public void Advance(double seconds, double rate = 1)
    {
        fraction += seconds * rate;
        while (fraction >= Dt) { Tick(); fraction -= Dt; }
    }
    public void Tick()
    {
        Ticks++;
        if (Ticks % 20 == 0) Board.Post();
        foreach (var e in Fleet) e.Tick();
        if (Time - lastRace < 300 || Train.Speed < 3) return;
        var bus = Fleet.Single(e => e.Stock.Kind == "road");
        if (bus.Direction != Local.Direction || bus.Train.Speed < 3 || (bus.Pose.Position - EnginePose.Position).Length > 100) return;
        lastRace = Time;
        const string race = "Bertie and Thomas race to the next stop";
        bus.Agent.Recall(race);
        Agent.Recall(race);
        Log("race", race);
    }
}

public sealed class Working
{
    readonly Simulation sim;
    readonly RailPath path;
    readonly Random random;
    readonly Dictionary<Stock, double> parked = [];
    readonly List<Step> steps = [];
    readonly List<(string id, double at)> gates = [];
    readonly bool front;
    bool granted, denied;
    double distance;
    int idleTicks;
    public Stock Stock { get; }
    public District District { get; }
    public EngineAgent Agent { get; }
    public Consist Train { get; }
    public SteamPlant? Steam { get; }
    public Controls Crew { get; private set; }
    public int Direction { get; private set; } = 1;
    public double WheelTravel { get; private set; }
    public double Idle => idleTicks * Simulation.Dt;
    public double MaxIdle { get; private set; }
    public Job? Job { get; private set; }
    public Dictionary<string, int> Completed { get; } = [];
    public string Terminal { get; private set; }
    public Pose Pose => path.Sample(distance);
    public bool NeedsService => Steam != null &&
        (Steam.Tank < Stock.WaterCapacity * .55 || Steam.Coal < Stock.CoalCapacity * .4);
    public bool AtServiceEnd => District.Shed != null &&
        District.Stops.MinBy(id => Math.Abs(path.At[id] - path.At[District.Shed])) == Terminal;
    public Step? Current => steps.ElementAtOrDefault(Agent.Index);
    public string? NextStop => steps.Skip(Agent.Index).FirstOrDefault(s => s.Action == "stop")?.Target;
    public IEnumerable<Vehicle> Vehicles
    {
        get
        {
            Vehicle At(Stock v, double s, bool moving)
            {
                var (edge, offset) = path.Locate(s);
                return new(v, edge.Sample(offset), moving, edge.Block, offset);
            }
            foreach (var (v, s) in parked) yield return At(v, s, false);
            foreach (var (v, offset) in Train.Offsets()) yield return At(v, distance + offset, true);
        }
    }
    internal Working(Simulation simulation, District district, int seed)
    {
        sim = simulation;
        District = district;
        random = new(seed);
        Stock = sim.Data.Roster[district.Engine];
        Agent = new(Stock, sim.Bus, seed);
        if (Stock.WaterCapacity > 0) Steam = new(Stock);
        path = sim.Data.Paths[district.Path];
        Terminal = district.Stops[0];
        distance = path.At[Terminal];
        front = district.Shed == null || path.At[district.Shed] < distance;
        Train = new(Stock, []);
        Train.Couple(district.Wagons.Select(id => sim.Data.Roster[id]), district.Path != "main" && front);
        if (district.Path != "main") Drop();
        foreach (var c in sim.Data.Route.Crossings)
        {
            if (c.Road == district.Path) gates.Add((c.Id, path.At[c.Id]));
            if (c.Rail != district.Path) continue;
            double x = sim.Data.Route.Nodes.Single(n => n.Id == c.Id).X;
            double lo = 0, hi = path.At.Values.Max();
            for (int i = 0; i < 40; i++)
            {
                double mid = (lo + hi) / 2;
                if (path.Sample(mid).Position.X < x) lo = mid; else hi = mid;
            }
            gates.Add((c.Id, lo));
        }
        if (!Agent.Request(sim.Dispatcher, Footprint())) throw new InvalidOperationException("Occupied start");
        Report();
    }
    internal void Assign(Job job)
    {
        Job = job;
        Agent.Restart();
        steps.Clear();
        void Leg(string to, string action, int seconds) =>
            steps.Add(new(job.Type, District.Path, to, 0, seconds, action, "original", "estimate"));
        if (job.Type == "Refuel")
        {
            Story("low", $"{Stock.Name} needs water or coal at {job.To}");
            Leg(job.To, "refuel", 22);
            Leg(Terminal, "return", 10);
        }
        else if (job.Type is "Passenger" or "Bus")
        {
            var stops = job.From == District.Stops[0] ? District.Stops : District.Stops.Reverse();
            if (Completed.Count != 0) stops = stops.Skip(1);
            foreach (var stop in stops) Leg(stop, "stop", District.Path == "main" ? sim.Data.Schedule.Steps.Single(s => s.Target == stop).Dwell : 12);
        }
        else
        {
            Leg(job.From, "couple", 12);
            Leg(job.To, "drop", 14);
            Leg(job.To, "clear", 10);
            if (Stock.Id == "diesel" && random.Next(3) == 0)
                Story("scheme", "Diesel plans to claim the neatest siding before tea");
        }
    }
    void Story(string kind, string text)
    {
        Agent.Recall(text);
        sim.Log(kind, text);
    }
    void Drop()
    {
        foreach (var (v, offset) in Train.Offsets().Skip(1)) parked.Add(v, distance + offset);
        Train.Uncouple();
    }
    void Couple()
    {
        double end = distance + (front ? 1 : -1) * Stock.Length / 2;
        foreach (var id in Job!.Wagons)
        {
            var v = sim.Data.Roster[id];
            double half = (front ? 1 : -1) * v.Length / 2;
            if (!parked.Remove(v, out double at) || Math.Abs(at - half - end) > .01)
                throw new InvalidOperationException("Coupler gap");
            end += 2 * half;
        }
        Train.Couple(Job.Wagons.Select(id => sim.Data.Roster[id]), front);
        sim.Board.Load(Job);
        if (random.Next(4) == 0) Story("bump", $"A cheeky buffer tap behind {Stock.Name}");
    }
    (double rear, double ahead) Extent()
    {
        double extra = Train.Vehicles.Skip(1).Sum(v => v.Length);
        return (Stock.Length / 2 + (Train.Pushing ? 0 : extra), Stock.Length / 2 + (Train.Pushing ? extra : 0));
    }
    IEnumerable<string> Footprint()
    {
        var (rear, ahead) = Extent();
        foreach (var b in path.Locks(distance - rear, distance + ahead)) yield return b;
        foreach (var (v, s) in parked)
            foreach (var b in path.Locks(s - v.Length / 2, s + v.Length / 2)) yield return b;
    }
    void Report() => sim.Dispatcher.Report(Stock.Id, Footprint());
    internal void Tick()
    {
        if (Train.Speed > .01) idleTicks = 0;
        else MaxIdle = Math.Max(MaxIdle, ++idleTicks * Simulation.Dt);
        if (Current is not Step step || sim.Time < Agent.Release)
        {
            IdlePlant();
            return;
        }
        double target = path.At[step.Target] + (step.Action == "clear" ? (front ? -24 : 24) : 0);
        double remaining = Math.Abs(target - distance);
        if (!granted)
        {
            Direction = target >= distance ? 1 : -1;
            var (rear, ahead) = Extent();
            var route = path.Locks(Math.Min(distance, target) - rear, Math.Max(distance, target) + ahead);
            if (!Agent.Request(sim.Dispatcher, route.Concat(Footprint())))
            {
                if (!denied) sim.Log("denial", $"{Stock.Name} waiting for {step.Target}");
                denied = true;
                IdlePlant();
                return;
            }
            granted = true;
            denied = false;
            if (remaining > 0) sim.Log("departure", $"{Stock.Name} for {step.Target}");
        }
        var pose = Pose;
        double limit = pose.Limit;
        foreach (var edge in path.Between(distance, target))
        {
            double ahead = Math.Max(0, Direction > 0 ? path.At[edge.From] - distance : distance - path.At[edge.To]);
            limit = Math.Min(limit, Math.Sqrt(edge.Limit * edge.Limit + .9 * ahead));
        }
        double clear = remaining;
        foreach (var (id, at) in gates)
        {
            double gap = Direction * (at - distance);
            if (gap > 0 && gap < remaining && !sim.Dispatcher.Approach(id, Stock.Id, gap))
                clear = Math.Min(clear, Math.Max(0, gap - 60));
        }
        bool coupling = step.Action == "couple";
        if (coupling) limit = Math.Min(limit, Math.Sqrt(.2 + .75 * Math.Max(0, remaining - 6)));
        Crew = Agent.Plan(new(clear, Train.Speed, limit, pose.Grade * Direction, Steam == null ? 1 : Steam.Pressure / Stock.Pressure,
            Steam?.Water ?? 0, Steam?.Fire ?? 0, clear > 0, coupling));
        double travel = Train.Advance(pose, Direction, Crew, Steam, Simulation.Dt);
        WheelTravel += Direction * Math.Min(remaining, travel);
        distance += Direction * Math.Min(remaining, travel);
        foreach (var (id, at) in gates)
        {
            double gap = Direction * (at - distance);
            if (gap <= 45) sim.Dispatcher.CheckGate(id, Stock.Id, Math.Abs(gap));
        }
        if (remaining <= travel)
        {
            if (Train.Speed > .65) throw new InvalidOperationException($"Overrun: {step.Target} {Train.Speed}");
            distance = target;
            Train.Hold();
            granted = false;
            sim.Log(coupling ? "coupling" : step.Action, $"{Stock.Name} · {step.Target}: {step.Action}");
            switch (step.Action)
            {
                case "refuel": sim.Board.Sites[step.Target].Load(); Steam!.Refill(); break;
                case "stop" when this == sim.Local: sim.Stop(step.Target); break;
                case "couple": Couple(); break;
                case "drop": Drop(); break;
            }
            Agent.Arrive(step, sim.Time);
            sim.Log("thought", Agent.Thought);
            if (Current == null)
            {
                if (Job!.Type != "Refuel") Terminal = Job.To;
                sim.Board.Finish(this);
                Job = null;
            }
        }
        Report();
    }
    void IdlePlant()
    {
        if (Steam == null) return;
        Crew = Agent.Plan(new(0, 0, 0, 0, Steam.Pressure / Stock.Pressure, Steam.Water, Steam.Fire, false, false));
        Steam.Advance(Crew, 0, Simulation.Dt);
    }
}
