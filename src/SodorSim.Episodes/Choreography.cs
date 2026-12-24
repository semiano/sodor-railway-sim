using System.Text.Json;
using SodorSim.Core;

namespace SodorSim.Episodes;

public record Move(string Id,string Path,double From,double To,int Facing);
public record Cue(int Scene,int Line,double Start,double Duration,double Speech,float[] Mouth,Move[] Moves);
public record Episode(int Version,string Id,DateTimeOffset Date,int Seed,string Model,decimal CostUsd,
    Script Script,Cue[] Timeline,double Duration,double Rate)
{
    public Cue At(double time) => Timeline.LastOrDefault(c=>c.Start<=time) ?? Timeline[0];
}
public static class Library
{
    public static void Save(string folder,Episode episode)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder,"episode.json"),JsonSerializer.SerializeToUtf8Bytes(episode,Protocol.Json));
    }
    public static Episode Load(string root,string id)
    {
        if (!Guid.TryParseExact(id,"N",out _)) throw new InvalidDataException("Invalid episode ID");
        var episode=JsonSerializer.Deserialize<Episode>(File.ReadAllBytes(Path.Combine(root,id,"episode.json")), Protocol.Json);
        if (episode?.Version!=1 || episode.Id!=id || episode.Timeline is not { Length: >0 })
            throw new InvalidDataException("Unknown episode format");
        return episode;
    }
    public static Episode[] Browse(string root)
    {
        Directory.CreateDirectory(root);
        var episodes=new List<Episode>();
        foreach (var path in Directory.EnumerateDirectories(root))
        {
            if (!Guid.TryParseExact(Path.GetFileName(path),"N",out _)) continue;
            try { episodes.Add(Load(root,Path.GetFileName(path))); }
            catch(Exception e) when (e is IOException or JsonException or InvalidDataException) { }
        }
        return episodes.OrderByDescending(e=>e.Date).ToArray();
    }
}

public static class Choreography
{
    public const double Title=7, Credits=11;
    public static Episode Plan(string id, Script script,Railway rail,short[]?[] audio,decimal cost,string model)
    {
        var lines=script.Lines().ToArray();
        var speech=lines.Select((b,i)=>audio[i]?.Length/(double)Score.Hz ?? Stories.Speech(b.Text)).ToArray();
        double rate=1;
        double[] Times() => lines.Select((b,i)=>Math.Max(3.2,speech[i]/rate+.75)).ToArray();
        var times=Times();
        while(times.Sum()>311)
        {
            rate+=.01;
            times=Times();
        }
        double slack=Math.Max(0,300-Title-Credits-times.Sum());
        double total=lines.Sum(b=>b.Seconds);
        var timeline=new List<Cue>();
        double start=Title;
        int index=0;
        for(int scene=0;scene<script.Scenes.Length;scene++)
        {
            var s=script.Scenes[scene];
            string location=s.Location=="MillGate"?"Knapford":s.Location;
            bool loop=s.Location=="Ffarquhar" && s.Beats.Any(b=>b.Action=="run_round") && s.Beats.Select(b=>b.Subject).Distinct().Count()==1;
            string track=loop?"loop":rail.Paths.First(p=>p.Value.At.ContainsKey(location)).Key;
            var path=rail.Paths[track];
            double end=path.At.Values.Max(), anchor=loop?path.At["loopEast"]-12:s.Location=="MillGate"?path.At["Knapford"]+300:path.At[location];
            var ids=s.Beats.Select(b=>b.Subject).Distinct().Where(x=>x!="bertie").ToArray();
            var pos=new Dictionary<string,double>();
            var facing=new Dictionary<string,int>();
            double last=anchor;
            for(int n=0;n<ids.Length;n++)
            {
                var vehicle=ids[n];
                int sign=n==0 ? 1 : -1;
                double half=rail.Roster[vehicle].Length/2;
                double mark=n==0 ? anchor-half-3 : last+half+4;
                if(s.Beats.First(b=>b.Subject==vehicle).Action=="arrive") mark-=sign*11;
                pos[vehicle]=Math.Clamp(mark,half,end-half);
                facing[vehicle]=sign;
                last=(n==0?anchor:mark+half);
            }
            if(s.Beats.Any(b=>b.Subject=="bertie"))
            {
                var road=rail.Paths["road"];
                string stop=road.At.ContainsKey(location+"Bus")?location+"Bus":"MillGate";
                pos["bertie"]=road.At[stop];
                facing["bertie"]=1;
            }
            string? wagon=null;
            bool attached=false;
            if(ids.Length>0 && rail.Roster[ids[0]].Kind=="engine" && s.Beats.Any(b=>b.Action is "couple" or "uncouple" or "bump"))
            {
                wagon="mail";
                attached=s.Beats.First(b=>b.Action is "couple" or "uncouple" or "bump").Action=="uncouple";
                pos[wagon]=pos[ids[0]]-(rail.Roster[ids[0]].Length+rail.Roster[wagon].Length)/2-(attached?0:2);
                facing[wagon]=1;
            }
            foreach(var b in s.Beats)
            {
                double duration=times[index]+slack*b.Seconds/total;
                string subject=b.Subject;
                double distance=Math.Min(Math.Min(28,.135*duration*duration),duration*(loop?2:3.9));
                double delta=facing[subject]*(b.Action switch
                {
                    "arrive"=>Math.Min(distance,11), "depart"=>distance,
                    "reverse" or "run_round"=>-distance, "bump"=>-Math.Min(distance,2), _=>0
                });
                if(wagon!=null && subject==ids[0] && b.Action is "couple" or "bump")
                    delta=pos[wagon]+(rail.Roster[subject].Length+rail.Roster[wagon].Length)/2-pos[subject];
                if(b.Action=="uncouple") attached=false;
                double half=rail.Roster[subject].Length/2;
                double lower=half, upper=(subject=="bertie"?rail.Paths["road"].At.Values.Max():end)-half;
                foreach(var (other,mark) in pos)
                {
                    if(other==subject || other=="bertie" || subject=="bertie") continue;
                    double clearance=half+rail.Roster[other].Length/2+(other==wagon?0:2);
                    if(other==wagon && attached && subject==ids[0]) { lower=Math.Max(lower,half+rail.Roster[other].Length); continue; }
                    if(mark<pos[subject]) lower=Math.Max(lower,mark+clearance);
                    else upper=Math.Min(upper,mark-clearance);
                }
                delta=lower<=upper?Math.Clamp(pos[subject]+delta,lower,upper)-pos[subject]:0;
                var moves=pos.Select(p=>new Move(p.Key,p.Key=="bertie"?"road":track,p.Value,
                    p.Value+((p.Key==subject || (attached && p.Key==wagon && subject==ids[0]))?delta:0),facing[p.Key])).ToArray();
                foreach(var move in moves) pos[move.Id]=move.To;
                if(b.Action=="couple") attached=true;
                timeline.Add(new(scene,index,start,duration,speech[index]/rate,Score.Envelope(audio[index]??[]),moves));
                start+=duration;
                index++;
            }
        }
        return new(1,id,DateTimeOffset.UtcNow,53,model,cost,script,timeline.ToArray(),start+Credits,rate);
    }

    public static VehicleState Sample(Railway rail,Cue cue,Move move,double time)
    {
        double u=Math.Clamp((time-cue.Start)/cue.Duration,0,1);
        double d=move.To-move.From;
        double mark=move.From+d*u*u*(3-2*u);
        var path=rail.Paths[move.Path];
        var pose=path.Sample(mark);
        var (edge,offset)=path.Locate(mark);
        var stock=rail.Roster[move.Id];
        return new(move.Id,stock.Name,edge.Block,offset,pose.Position,pose.Yaw+(move.Facing<0?Math.PI:0),
            pose.Grade*move.Facing,Math.Abs(d)*6*u*(1-u)/cue.Duration,move.Id,null,null,stock.Kind!,0,0,
            mark*move.Facing,move.Facing,"");
    }
}
