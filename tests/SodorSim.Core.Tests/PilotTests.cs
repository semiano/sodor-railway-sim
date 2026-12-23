using SodorSim.Core;

public class PilotTests
{
    static readonly Railway Rail = new();
    static Stock Engine => Rail.Roster[Rail.Schedule.Engine];

    [Fact]
    public void FourRoundTripsReturnIntactWithBoundedHistory()
    {
        var sim = new Simulation(Rail);
        string[] order = ["Dryaw", "Toryreck", "Elsbridge", "Hackenbeck", "Ffarquhar",
            "Hackenbeck", "Elsbridge", "Toryreck", "Dryaw", "Knapford"];
        for (int cycle = 1; cycle <= 4; cycle++)
        {
            while (sim.StopCount < cycle * order.Length + 1 && sim.Time < 21600) sim.Tick();
            Assert.Equal(cycle * order.Length + 1, sim.StopCount);
            Assert.Equal(order, sim.Stops.TakeLast(order.Length).Select(s => s.Station));
            Assert.Equal(2 * cycle, sim.Local.Completed["Passenger"]);
            Assert.Equal(new[] { "thomas", "annie", "clarabel" }, sim.Train.Vehicles.Select(s => s.Id));
            Assert.Equal(0, sim.Dispatcher.Conflicts);
            Assert.InRange(sim.Agent.Memory.Count, 1, 64);
            Assert.InRange(sim.Agent.Highlights.Count, 1, 64);
            Assert.InRange(sim.Stops.Count, 1, 64);
        }
    }

    [Fact]
    public void PassengerCoachesReportToTheirEngineOnTheOutboundRun()
    {
        var sim = new Simulation(Rail);
        Assert.Equal(new[] { "thomas", "annie", "clarabel" }, sim.Train.Vehicles.Select(v => v.Id));
        var reports = new List<Message>();
        sim.Bus.Sent += m => { if (m.From is "Annie" or "Clarabel") reports.Add(m); };
        for (int i = 0; i < 72000 && sim.StopCount < 6; i++) sim.Tick();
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
        var toby = sim.Fleet.Single(e => e.Stock.Id == "toby");
        int delivered = toby.Completed["Stone"];
        for (int i = 0; i < 12000 && toby.Completed["Stone"] == delivered; i++) sim.Tick();
        Assert.True(toby.Completed["Stone"] > delivered);
        Assert.Equal("StoneDepot", toby.Terminal);
        Assert.Single(toby.Train.Vehicles);
        Assert.Equal(0, sim.Dispatcher.Conflicts);
        Assert.Equal(2, toby.Vehicles.Count(v => !v.Moving && v.Pose.Position.X is > 14120 and < 14140));
        Assert.Equal(2, sim.Vehicles.Count(v => v.Stock.Kind == "coach" && v.Moving));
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
        Assert.Equal(Protocol.Encode("snapshot", a.Ticks, Snapshot.Capture(a, 1)),
            Protocol.Encode("snapshot", b.Ticks, Snapshot.Capture(b, 1)));
    }
    [Fact]
    public void SixHoursOfWorkKeepAllDistrictsActive()
    {
        var sim = new Simulation(Rail);
        var kinds = new HashSet<string>();
        bool low = false, refilled = false;
        for (int i = 0; i < 432000; i++)
        {
            sim.Tick();
            if (i % 20 != 0) continue;
            var wagons = sim.Board.Jobs.Where(j => j.Status == "assigned").SelectMany(j => j.Wagons).ToArray();
            Assert.Equal(wagons.Length, wagons.Distinct().Count());
            if (sim.Local.NeedsService) low = true;
            if (low && sim.Local.Job?.Type == "Refuel" && sim.Steam.Tank > Engine.WaterCapacity * .99)
            {
                Assert.InRange(Math.Abs(sim.EnginePose.Position.X + 63), 0, 1);
                refilled = true;
                low = false;
            }
        }
        Assert.True(refilled);
        Assert.All(sim.Fleet, e =>
        {
            Assert.InRange(e.MaxIdle, 0, 60);
            Assert.True(e.Completed.Values.Sum() > 1);
            kinds.UnionWith(e.Completed.Keys);
            Assert.InRange(e.Agent.Memory.Count, 1, 64);
        });
        Assert.Subset(kinds, new HashSet<string> { "Stone", "Milk", "Mail", "Coal", "Goods", "Harbour goods", "Shunt", "Empty", "Bus", "Passenger", "Refuel" });
        Assert.Equal(0, sim.Dispatcher.CrossingConflicts);
        Assert.Equal(0, sim.Dispatcher.Conflicts);
    }
    [Fact]
    public void CrossingKeepsTheOtherModeOutUntilTheTailClears()
    {
        var d = new Dispatcher();
        Assert.True(d.Approach("gate", "road", 150));
        Assert.False(d.Approach("gate", "rail", 90));
        d.CheckGate("gate", "road", 40);
        Assert.False(d.Approach("gate", "rail", 70));
        d.CheckGate("gate", "road", 56);
        Assert.True(d.Approach("gate", "rail", 65));
        Assert.False(d.Approach("gate", "road", 150));
    }
    [Fact]
    public void CircularRequestsReleaseOnlySpeculativeLocks()
    {
        var d = new Dispatcher();
        string? recovery = null;
        d.Recovery += text => recovery = text;
        Assert.True(d.Request("one", ["tail", "a"]));
        d.Report("one", ["tail"]);
        Assert.True(d.Request("two", ["b"]));
        Assert.False(d.Request("one", ["b"]));
        Assert.False(d.Request("two", ["a"]));
        Assert.NotNull(recovery);
        Assert.True(d.Request("two", ["a"]));
        Assert.True(d.Request("one", ["b"]));
        Assert.False(d.Request("two", ["tail"]));
    }
}
