using SodorSim.Core;

public class PilotTests
{
    static readonly Railway Rail=new();
    static Stock Engine=>Rail.Roster[Rail.Schedule.Engine];

    [Fact]
    public void PressureGovernsEffort()
    {
        var boiler=new SteamPlant(Engine);
        Assert.True(boiler.Effort(550000,1,.7)<boiler.Effort(1100000,1,.7));
    }

    [Fact]
    public void WeakFireLosesGroundOnTheBank()
    {
        double Climb(double fire,double feed)
        {
            var boiler=new SteamPlant(Engine,fire);
            var train=new Consist(Engine,Rail.Schedule.Coaches.Select(id=>Rail.Roster[id]));
            double metres=0;
            for(int i=0;i<3000;i++)
                metres+=train.Advance(new(default,0,.016,0,18),1,new(.8,.55,0,feed,boiler.Water<1600),boiler,.05);
            return metres;
        }
        Assert.True(Climb(.85,.4)>Climb(.08,0)*1.2);
    }

    [Fact]
    public void LocksAreAtomicAndCannotBeReleasedUnderTheTail()
    {
        var dispatcher=new Dispatcher();
        Assert.True(dispatcher.Request("a",["west","points"]));
        dispatcher.Report("a",["points"]);
        Assert.True(dispatcher.Request("a",["east"]));
        Assert.False(dispatcher.Request("b",["west","points"]));
        Assert.True(dispatcher.Request("c",["west"]));
        dispatcher.Report("a",["east"]);
        dispatcher.Request("a",["east"]);
        Assert.True(dispatcher.Request("b",["points"]));
    }

    static Simulation Run()
    {
        var sim=new Simulation(Rail,17);
        for(int i=0;i<72000;i++) sim.Tick();
        return sim;
    }
    [Fact]
    public void PassengerOrderAndDwell()
    {
        var sim=Run();
        Assert.Equal(new[]{"Knapford","Dryaw","Toryreck","Elsbridge","Hackenbeck","Ffarquhar"},sim.Stops.Select(s=>s.Station));
        Assert.All(sim.Stops.Zip(sim.Stops.Skip(1)),pair=>Assert.True(pair.Second.Time>pair.First.Time+15));
    }
    [Fact]
    public void ShuntLeavesStoneInDeliverySiding()
    {
        var sim=Run();
        Assert.True(sim.Finished);
        Assert.Single(sim.Train.Vehicles);
        Assert.Equal(0,sim.Dispatcher.Conflicts);
        Assert.Equal(2,sim.Vehicles.Count(v=>v.Stock.Kind=="truck" && !v.Moving && v.Pose.Position.X>14140));
        Assert.Equal(2,sim.Vehicles.Count(v=>v.Stock.Kind=="coach" && !v.Moving && v.Pose.Position.X<14100));
    }
    [Fact]
    public void SameSeedReplaysExactly()
    {
        var a=Run();
        var b=Run();
        Assert.Equal(a.Agent.Memory,b.Agent.Memory);
        Assert.Equal(a.Agent.Thought,b.Agent.Thought);
        Assert.Equal(a.Steam.Coal,b.Steam.Coal);
        Assert.Equal(a.Vehicles,b.Vehicles);
    }
}
