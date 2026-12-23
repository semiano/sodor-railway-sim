using SodorSim.Core;

public class PilotTests
{
    static readonly Railway Rail = new();
    static Stock Engine => Rail.Roster[Rail.Schedule.Engine];

    [Fact]
    public void FourCyclesReturnIntactOnTheClockWithBoundedHistory()
    {
        var sim = new Simulation(Rail);
        var order = Rail.Schedule.Steps.Where(s => s.Action == "stop").Select(s => s.Target).ToArray();
        for (int cycle = 1; cycle <= 4; cycle++)
        {
            long end = cycle * Rail.Schedule.CycleSeconds * 20L;
            while (sim.Ticks < end) sim.Tick();
            Assert.Equal(cycle, sim.Cycles);
            Assert.Equal(cycle * order.Length, sim.StopCount);
            Assert.Equal(order, sim.Stops.TakeLast(order.Length).Select(s => s.Station));
            Assert.Equal((cycle - 1) * Rail.Schedule.CycleSeconds + Simulation.Dt, sim.Stops[^order.Length].Time, 6);
            Assert.Equal(new[] { "thomas", "annie", "clarabel" }, sim.Train.Vehicles.Select(s => s.Id));
            Assert.Equal(0, sim.Dispatcher.Conflicts);
            Assert.InRange(sim.Agent.Memory.Count, 1, 64);
            Assert.InRange(sim.Agent.Highlights.Count, 1, 64);
            Assert.InRange(sim.Stops.Count, 1, 64);
        }
    }

    [Fact]
    public void PassengerCoachesReportToTheirEngineBeforeDetachment()
    {
        var sim = new Simulation(Rail);
        Assert.Equal(new[] { "thomas", "annie", "clarabel" }, sim.Train.Vehicles.Select(v => v.Id));
        var reports = new List<Message>();
        sim.Bus.Sent += reports.Add;
        for (int i = 0; i < 72000; i++) sim.Tick();
        Assert.Equal(new[] { "Annie", "Clarabel", "Annie", "Clarabel", "Annie", "Clarabel" }, reports.Select(m => m.From));
        Assert.All(reports, m =>
        {
            Assert.Equal("thomas", m.To);
            Assert.Contains($"{m.From}: {m.Text}", sim.Agent.Memory);
        });
        Assert.StartsWith("Thomas:", sim.Agent.Thought);
        Assert.Equal(Rail.Roster["troublesome_trucks"].Instances, Rail.Schedule.Trucks);
    }

    [Fact]
    public void EngineUsesRosterSuppliesAndAdhesiveWeight()
    {
        var plant = new SteamPlant(Engine with { WaterCapacity = 3010, CoalCapacity = 2700, AdhesiveMass = 10000 });
        Assert.Equal(3010, plant.Tank);
        Assert.Equal(2700, plant.Coal);
        Assert.Equal(.21 * 10000 * 9.81, plant.Advance(new(1, .75, 0, 0, false), 0, Simulation.Dt), 5);
    }

    [Fact]
    public void PressureGovernsEffort()
    {
        var boiler = new SteamPlant(Engine);
        Assert.True(boiler.Effort(550000, 1, .7) < boiler.Effort(1100000, 1, .7));
    }

    [Fact]
    public void WeakFireLosesGroundOnTheBank()
    {
        double Climb(double fire, double feed)
        {
            var boiler = new SteamPlant(Engine, fire);
            var train = new Consist(Engine, Rail.Schedule.Coaches.Select(id => Rail.Roster[id]));
            double metres = 0;
            for (int i = 0; i < 3000; i++)
                metres += train.Advance(new(default, 0, .016, 0, 18), 1, new(.8, .55, 0, feed, boiler.Water < 1600), boiler, .05);
            return metres;
        }
        Assert.True(Climb(.85, .4) > Climb(.08, 0) * 1.2);
    }

    [Fact]
    public void LocksAreAtomicAndCannotBeReleasedUnderTheTail()
    {
        var dispatcher = new Dispatcher();
        Assert.True(dispatcher.Request("a", ["west", "points"]));
        dispatcher.Report("a", ["points"]);
        Assert.True(dispatcher.Request("a", ["east"]));
        Assert.False(dispatcher.Request("b", ["west", "points"]));
        Assert.True(dispatcher.Request("c", ["west"]));
        dispatcher.Report("a", ["east"]);
        dispatcher.Request("a", ["east"]);
        Assert.True(dispatcher.Request("b", ["points"]));
    }

    static Simulation Run()
    {
        var sim = new Simulation(Rail, 17);
        for (int i = 0; i < 72000; i++) sim.Tick();
        return sim;
    }
    [Fact]
    public void PassengerOrderAndDwell()
    {
        var sim = new Simulation(Rail);
        for (int i = 0; i < 72000 && sim.Stops.Count < 6; i++)
        {
            int previous = sim.Stops.Count;
            sim.Tick();
            if (sim.Stops.Count == previous) continue;
            var arrival = sim.Stops.Last();
            var step = Rail.Schedule.Steps[previous];
            var at = sim.EnginePose.Position;
            while (sim.Time + Simulation.Dt < Math.Max(arrival.Time, arrival.Due) + step.Dwell)
            {
                sim.Tick();
                Assert.Equal(at, sim.EnginePose.Position);
                Assert.Equal(0, sim.Train.Speed);
            }
        }
        Assert.Equal(new[] { "Knapford", "Dryaw", "Toryreck", "Elsbridge", "Hackenbeck", "Ffarquhar" }, sim.Stops.Select(s => s.Station));
    }
    [Fact]
    public void DeniedRoadHoldsTrainUntilReleased()
    {
        var sim = new Simulation(Rail);
        var start = sim.EnginePose;
        Assert.True(sim.Dispatcher.Request("relief", ["east:Dryaw"]));
        for (int i = 0; i < 600; i++) sim.Tick();
        Assert.Equal(start, sim.EnginePose);
        sim.Dispatcher.Request("relief", []);
        for (int i = 0; i < 80; i++) sim.Tick();
        Assert.True(sim.Train.Speed > 0);
    }
    [Fact]
    public void OnlyRecipientRemembersPeerMessage()
    {
        var bus = new MessageBus();
        var first = new EngineAgent(Engine, bus, 4);
        var other = new EngineAgent(Engine with { Id = "relief" }, bus, 5);
        bus.Send(new(Engine.Id, "relief", "Hold at the home signal"));
        Assert.Empty(first.Memory);
        Assert.Contains("Hold at the home signal", Assert.Single(other.Memory));
    }
    [Fact]
    public void ShuntLeavesStoneInDeliverySiding()
    {
        var sim = Run();
        Assert.True(sim.Finished);
        Assert.Single(sim.Train.Vehicles);
        Assert.Equal(0, sim.Dispatcher.Conflicts);
        Assert.Equal(2, sim.Vehicles.Count(v => v.Stock.Kind == "truck" && !v.Moving && v.Pose.Position.X > 14140));
        Assert.Equal(2, sim.Vehicles.Count(v => v.Stock.Kind == "coach" && !v.Moving && v.Pose.Position.X < 14100));
    }
    [Fact]
    public void SameSeedReplaysExactly()
    {
        var a = Run();
        var b = Run();
        Assert.Equal(a.Agent.Memory, b.Agent.Memory);
        Assert.Equal(a.Agent.Thought, b.Agent.Thought);
        Assert.Equal(a.Steam.Coal, b.Steam.Coal);
        Assert.Equal(a.Vehicles, b.Vehicles);
    }
}
