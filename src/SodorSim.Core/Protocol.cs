using System.Text.Json;

namespace SodorSim.Core;

public record Envelope<T>(int V, string Type, long Tick, T Data);
public record Block(string Id, string Signal, string To, double Length, IReadOnlyList<Point> Points);
public record World(Route Route, Schedule Schedule, Stock[] Roster, Block[] Blocks)
{
    public static World Describe(Railway rail)
    {
        var plan = rail.Schedule;
        string[] ids = [.. plan.Districts.SelectMany(d => d.Wagons.Prepend(d.Engine)).Distinct(), "sir_topham_hatt"];
        return new(rail.Route, plan, ids.Select(id => rail.Roster[id]).ToArray(),
            rail.Edges.Select(e => new Block(e.Block, e.From, e.To, e.Length, e.Geometry)).ToArray());
    }
}

public record SteamState(double Pressure, double Water, double Fire, double Regulator, double Cutoff, double ExhaustRate, double Tank, double Coal, double Vent, bool Inject);
public record GateState(string Id, string? Owner, bool Closed);
public record DutyState(int Step, string Name, string Action, string Target, string? NextStop, double Lateness);
public record VehicleState(string Id, string Name, string Edge, double Offset, Point Position, double Heading,
    double Grade, double Speed, string? Consist, SteamState? Steam, DutyState? Duty, string Kind,
    double Idle, double MaxIdle, double WheelTravel, int Direction, string Thought);
public record Snapshot(double SimTime, double TimeScale, int Direction, double WheelTravel, long Stops, int Conflicts,
    string Mood, string Thought, string LastMessage, string[] Occupied, string[] Granted, VehicleState[] Vehicles,
    Job[] Jobs, DepotState[] Industries, GateState[] Crossings, RailEvent[] Events, int CrossingConflicts)
{
    public bool Paused => TimeScale == 0;

    public static Snapshot Capture(Simulation sim, double scale)
    {
        var agent = sim.Agent;
        IEnumerable<VehicleState> CaptureFleet(Working e)
        {
            var duty = e.Current is Step step ? new DutyState(e.Agent.Index, step.Duty, step.Action, step.Target, e.NextStop, 0) : null;
            var steam = e.Steam is SteamPlant p ? new SteamState(p.Pressure, p.Water, p.Fire, e.Crew.Regulator,
                e.Crew.Cutoff, p.Exhaust, p.Tank, p.Coal, p.Vent, e.Crew.Inject) : null;
            return e.Vehicles.Select(v => new VehicleState(v.Stock.Id, v.Stock.Name, v.Edge, v.Offset,
                v.Pose.Position, v.Pose.Yaw, v.Pose.Grade, v.Moving ? e.Train.Speed : 0,
                v.Moving ? e.Stock.Id : null, v.Stock == e.Stock ? steam : null, v.Moving ? duty : null,
                v.Stock.Kind!, e.Idle, e.MaxIdle, e.WheelTravel, e.Direction, e.Agent.Thought));
        }
        var blocks = sim.Data.Edges.Select(e => e.Block);
        return new(sim.Time, scale, sim.Local.Direction, sim.Local.WheelTravel, sim.StopCount, sim.Dispatcher.Conflicts,
            agent.Mood, agent.Thought, agent.LastMessage,
            blocks.Where(sim.Dispatcher.Occupied.ContainsKey).ToArray(),
            blocks.Where(sim.Dispatcher.Granted).ToArray(), sim.Fleet.SelectMany(CaptureFleet).ToArray(),
            sim.Board.Jobs.ToArray(), sim.Board.Sites.Values.Select(s => new DepotState(s.Id, s.Stock, s.Capacity, s.Delivered)).ToArray(),
            sim.Data.Route.Crossings.Select(c =>
            {
                var owner = sim.Dispatcher.GateOwner(c.Id);
                return new GateState(c.Id, owner, owner != null && sim.Data.Roster[owner].Kind != "road");
            }).ToArray(), sim.Events.TakeLast(16).ToArray(), sim.Dispatcher.CrossingConflicts);
    }
}

public record DepotState(string Id, int Stock, int Capacity, int Delivered);

public static class Protocol
{
    public const int Version = 3;
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static byte[] Encode<T>(string type, long tick, T data) =>
        JsonSerializer.SerializeToUtf8Bytes(new Envelope<T>(Version, type, tick, data), Json);
}
