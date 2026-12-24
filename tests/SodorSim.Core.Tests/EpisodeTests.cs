using SodorSim.Core;
using SodorSim.Episodes;

public class EpisodeTests
{
    [Fact]
    public void ScriptRepairsStagingButRejectsAnEmptyScene()
    {
        var story=Stories.Demo();
        story.Scenes[0].Beats[0]=story.Scenes[0].Beats[0] with {Speaker="toby",Subject="nobody",Seconds=-1};
        var fixedBeat=Stories.Repair(story).Lines().First();
        Assert.Equal("toby",fixedBeat.Subject);
        Assert.Equal("face",fixedBeat.Shot);
        Assert.True(fixedBeat.Seconds>=3);
        story.Scenes[0]=story.Scenes[0] with {Beats=[]};
        Assert.Throws<InvalidDataException>(()=>Stories.Repair(story));
    }
    [Fact]
    public async Task ReservationsBlockParallelOverspend()
    {
        var budget=new Budget();
        var gate=new TaskCompletionSource();
        int calls=0;
        var tasks=Enumerable.Range(0,20).Select(_=>budget.Buy<string>(.4m,async ()=>
        {
            Interlocked.Increment(ref calls);
            await gate.Task;
            return ("clip",.3m);
        })).ToArray();
        gate.SetResult();
        var results=await Task.WhenAll(tasks);
        Assert.Equal(5,calls);
        Assert.Equal(1.5m,budget.Spent);
        Assert.Equal(15,results.Count(t=>t==null));
    }
    [Fact]
    public void RunRoundUsesThePassingLoopAndCouplingMovesTheWagon()
    {
        var rail=new Railway();
        var story=Stories.Demo();
        var first=story.Scenes[0];
        first.Beats[0]=first.Beats[0] with {Action="run_round"};
        story.Scenes[0]=first with {Location="Ffarquhar"};
        var next=story.Scenes[1].Beats;
        next[0]=next[0] with {Action="couple"};
        next[1]=next[1] with {Action="depart"};
        var e=Choreography.Plan(Guid.NewGuid().ToString("N"),story,rail,new short[]?[story.Lines().Count()],0,"fake");
        var cue=e.Timeline[0];
        var engine=Assert.Single(cue.Moves);
        Assert.Equal("loopWest:loopEast",Choreography.Sample(rail,cue,engine,cue.Start+1).Edge);
        var travelling=e.Timeline.First(c=>c.Scene==1 && c.Line==first.Beats.Length+1);
        var driver=travelling.Moves[0];
        var wagon=travelling.Moves[1];
        Assert.True(wagon.To>wagon.From);
        Assert.Equal(driver.To-driver.From,wagon.To-wagon.From,6);
        Assert.Equal((rail.Roster[driver.Id].Length+rail.Roster[wagon.Id].Length)/2,driver.To-wagon.To,6);
    }
    [Fact]
    public void EnvelopeOpensAndClosesSmoothly()
    {
        short[] samples=Enumerable.Range(0,Score.Hz).Select(i=>i<4800 || i>=18000?(short)0:(short)(8000*Math.Sin(i*.12))).ToArray();
        var envelope=Score.Envelope(samples);
        Assert.Equal(0,envelope[0]);
        Assert.InRange(envelope[10],.1f,.95f);
        Assert.True(envelope[20]>.95);
        Assert.True(envelope[^1]<.01);
    }
    [Theory]
    [InlineData(0)]
    [InlineData(16)]
    public void DeterministicTrackBoundReplayAndPackage(int seconds)
    {
        var rail=new Railway();
        var story=Stories.Demo();
        string id=Guid.NewGuid().ToString("N");
        var samples=seconds==0?null:new short[seconds*Score.Hz];
        var episode=Choreography.Plan(id,story,rail,story.Lines().Select(_=>samples).ToArray(),0,"fake");
        Assert.InRange(episode.Duration,270,330);
        string root=Path.Combine(AppContext.BaseDirectory,id);
        try
        {
            Library.Save(Path.Combine(root,id),episode);
            var loaded=Assert.Single(Library.Browse(root));
            var json=File.ReadAllText(Path.Combine(root,id,"episode.json"));
            Assert.DoesNotContain("OPENAI_API_KEY",json);
            if(Environment.GetEnvironmentVariable("OPENAI_API_KEY") is {Length:>0} key) Assert.DoesNotContain(key,json);
            foreach(var cue in episode.Timeline)
            {
                var move=cue.Moves[0];
                var last=Choreography.Sample(rail,cue,move,cue.Start);
                for(double t=cue.Start;t<cue.Start+cue.Duration;t+=.1)
                {
                    var state=Choreography.Sample(rail,cue,move,t);
                    Assert.Equal(state,Choreography.Sample(rail,loaded.At(t),loaded.At(t).Moves[0],t));
                    var edge=rail.Edges.Single(e=>e.Block==state.Edge);
                    Assert.InRange(state.Offset,0,edge.Length);
                    Assert.Equal(edge.Sample(state.Offset).Position,state.Position);
                    Assert.True((state.Position-last.Position).Length<1);
                    last=state;
                }
            }
        }
        finally { if(Directory.Exists(root)) Directory.Delete(root,true); }
    }
}
