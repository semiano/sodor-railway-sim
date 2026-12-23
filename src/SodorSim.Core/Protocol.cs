using System.Text.Json;

namespace SodorSim.Core;

public record Envelope<T>(int V, string Type, long Tick, T Data);
public record Block(string Id, string Signal, string To, double Length, IReadOnlyList<Point> Points);
public record World(Route Route, Schedule Schedule, Stock[] Roster, Block[] Blocks)
{
    public static World Describe(Railway rail)
    {
        var plan = rail.Schedule;
        string[] ids = [plan.Engine, .. plan.Coaches, .. plan.Trucks];
        return new(rail.Route, plan, ids.Select(id => rail.Roster[id]).ToArray(),
            rail.Edges.Select(e => new Block(e.Block, e.From, e.To, e.Length, e.Geometry)).ToArray());
    }
}

public record SteamState(double Pressure, double Water, double Fire, double Regulator, double Cutoff, double ExhaustRate);
public record DutyState(int Step, string Name, string Action, string Target, string? NextStop, double Lateness);
public record VehicleState(string Id, string Name, string Edge, double Offset, Point Position, double Heading,
    double Grade, double Speed, string? Consist, SteamState? Steam, DutyState? Duty);
public record Snapshot(double SimTime, double TimeScale, int Direction, double WheelTravel, long Stops, int Conflicts,
    string Mood, string Thought, string LastMessage, string[] Occupied, string[] Granted, VehicleState[] Vehicles)
{
    public static Snapshot Capture(Simulation sim, double scale)
    {
        var plan = sim.Data.Schedule;
        var agent = sim.Agent;
        var plant = sim.Steam;
        var step = sim.Current;
        var nextStop = plan.Steps.Skip(agent.Index).Concat(plan.Steps).FirstOrDefault(s => s.Action == "stop");
        var duty = step == null ? null : new DutyState(agent.Index, step.Duty, step.Action, step.Target,
            nextStop?.Target, step.Action == "stop" ? Math.Max(0, sim.Time - sim.Due) : 0);
        var steam = new SteamState(plant.Pressure, plant.Water, plant.Fire, sim.Crew.Regulator, sim.Crew.Cutoff, plant.Exhaust);
        var blocks = sim.Data.Edges.Select(e => e.Block);
        return new(sim.Time, scale, sim.Direction, sim.WheelTravel, sim.StopCount, sim.Dispatcher.Conflicts,
            agent.Mood, agent.Thought, agent.LastMessage,
            blocks.Where(sim.Dispatcher.Occupied.ContainsKey).ToArray(),
            blocks.Where(b => sim.Dispatcher.Owns(plan.Engine, b)).ToArray(),
            sim.Vehicles.Select(v => new VehicleState(v.Stock.Id, v.Stock.Name, v.Edge, v.Offset,
                v.Pose.Position, v.Pose.Yaw, v.Pose.Grade, v.Moving ? sim.Train.Speed : 0,
                v.Moving ? plan.Engine : null, v.Stock.Id == plan.Engine ? steam : null,
                v.Moving ? duty : null)).ToArray());
    }
}

public static class Protocol
{
    public const int Version = 1;
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static byte[] Encode<T>(string type, long tick, T data) =>
        JsonSerializer.SerializeToUtf8Bytes(new Envelope<T>(Version, type, tick, data), Json);
}
