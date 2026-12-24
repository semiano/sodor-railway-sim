using System.Text.Json;
using SodorSim.Core;

namespace SodorSim.Episodes;

public record Beat(string Speaker, string Text, string Emotion, string Delivery, string Subject,
    string Action, string Shot, string Music, string Sfx, double Seconds);
public record Scene(string Location, string Time, string Weather, Beat[] Beats);
public record Script(string Title, string Synopsis, string Moral, string[] Cast, Scene[] Scenes)
{
    public IEnumerable<Beat> Lines() => Scenes.SelectMany(s => s.Beats);
}

public static class Stories
{
    public static readonly string[] Vehicles = ["percy","toby","edward","thomas","diesel","annie","clarabel","bertie","troublesome_trucks"];
    public static readonly string[] Speakers = [..Vehicles,"narrator","sir_topham_hatt"];
    static readonly string[] Locations = ["Knapford","Dryaw","Toryreck","Elsbridge","Hackenbeck","Ffarquhar","Harbour","Quay","Dairy","BranchShed","GoodsYard","Quarry","StoneDepot","MillGate"];
    static readonly string[] Actions = ["wait","arrive","depart","reverse","couple","uncouple","run_round","bump","steam"];
    static readonly string[] Shots = ["wide","dolly","low","face","reaction","cutaway"];
    static readonly string[] Emotions = ["happy","cross","worried","cheeky","sleepy","surprised","calm"];
    static readonly string[] Effects = ["whistle","brake","coupling","birds","puff","none"];
    static readonly string[] Music = ["pastoral","mischief","trouble","home","quiet"];

    static object Fields(Dictionary<string,object> fields) =>
        new { type="object", properties=fields, required=fields.Keys.ToArray(), additionalProperties=false };
    static object Choice(string[] options) => new { type="string", @enum=options };
    static object ListOf(object items) => new { type="array", items };
    public static object Schema()
    {
        var text = new { type="string" };
        var beat = Fields(new()
        {
            ["speaker"]=Choice(Speakers), ["text"]=text, ["emotion"]=Choice(Emotions), ["delivery"]=text,
            ["subject"]=Choice(Vehicles), ["action"]=Choice(Actions), ["shot"]=Choice(Shots),
            ["music"]=Choice(Music), ["sfx"]=Choice(Effects), ["seconds"]=new { type="number" }
        });
        var scene = Fields(new()
        {
            ["location"]=Choice(Locations), ["time"]=Choice(["morning","noon","evening"]),
            ["weather"]=Choice(["sunny","mist","cloudy"]), ["beats"]=ListOf(beat)
        });
        var schema = Fields(new()
        {
            ["title"]=text, ["synopsis"]=text, ["moral"]=text, ["cast"]=ListOf(Choice(Speakers)), ["scenes"]=ListOf(scene)
        });
        return new { type="json_schema", json_schema=new { name="episode", strict=true, schema } };
    }
    public static double Speech(string text) => text.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).Length / 2.45;

    public static Script Repair(Script script)
    {
        static string Clean(string? s, int limit)
        {
            if (string.IsNullOrWhiteSpace(s) || s.Length > limit || s.Any(char.IsControl))
                throw new InvalidDataException("Missing, malformed or overlong script field.");
            return s.Trim();
        }
        static string Pick(string s, string[] set, string fallback) => set.Contains(s) ? s : fallback;
        if (script.Scenes is not {Length: >= 2 and <= 16} || script.Scenes.Any(s=>s?.Beats is not {Length: >0})
            || script.Lines().Count() is < 12 or > 65) throw new InvalidDataException("Expected 2–16 scenes and 12–65 beats.");
        var scenes = script.Scenes.Select(s => new Scene(Pick(s.Location,Locations,"Knapford"),
            Pick(s.Time,["noon","evening"],"morning"), Pick(s.Weather,["mist","cloudy"],"sunny"),
            s.Beats.Select(b =>
            {
                if (b == null) throw new InvalidDataException("Empty beat");
                var speaker = Pick(b.Speaker, Speakers, "narrator");
                bool dialogue = Vehicles.Contains(speaker);
                var text = Clean(b.Text,300);
                return new Beat(speaker,text,Pick(b.Emotion,Emotions,"calm"),Clean(b.Delivery,150),
                    dialogue ? speaker : Pick(b.Subject,Vehicles,"edward"),Pick(b.Action,Actions,"wait"),
                    dialogue ? "face" : Pick(b.Shot,Shots,"low"), Pick(b.Music,Music,"quiet"), Pick(b.Sfx,Effects,"none"),
                    Math.Clamp(Math.Max(Speech(text)+.55, b.Seconds),3,20));
            }).ToArray())).ToArray();
        for(int i=0;i<scenes.Length;i++)
        {
            var scene=scenes[i];
            if(scene.Beats.Any(b=>b.Subject=="bertie") && scene.Location is not ("Knapford" or "Dryaw" or "Toryreck" or "MillGate"))
                scenes[i]=scene with { Location="Knapford" };
        }
        var cast = scenes.SelectMany(s=>s.Beats).SelectMany(b=>new[]{b.Speaker,b.Subject}).Distinct().ToArray();
        return new(Clean(script.Title,80),Clean(script.Synopsis,400),Clean(script.Moral,220),cast,scenes);
    }

    public static Script Demo()
    {
        string[][] lines =
        [
            ["A small red flag hung from the station clock. It was put there to remind the porter to wind it.",
             "Edward noticed it as he drew in. He had never seen a flag quite so high above the platform.",
             "Is the line closed, then? I should hate to keep the market people waiting for their tea.",
             "The porter smiled, but just then a very small boy ran up, waving both arms."],
            ["The boy had left a parcel on the bench. The bench was empty. Only a piece of brown string remained.",
             "Perhaps somebody mistook it for their own. What did you put in it?",
             "It was a little wooden boat. His grandfather had made it especially for the regatta that very afternoon.",
             "Edward promised to watch for a brown parcel. At Dryaw he asked the guard to look in every compartment."],
            ["There was a brown parcel in the luggage rack. The guard carefully read the label and shook his head.",
             "Six woolly socks! I don't suppose they'd sail very far, even with a good following wind.",
             "At the next station a lady had a large parcel under her arm, but it contained a new hat.",
             "All along the line people began to look for the little boat. Nobody thought to look up."],
            ["By lunchtime Edward was rather discouraged. Then he saw the clock again. The red flag was still there.",
             "That's odd. The wind is blowing towards the sea, yet that flag points towards the hills!",
             "The porter climbed a ladder. Behind the clock, safe from muddy boots, was the little wooden boat.",
             "Its paper had come loose. What Edward had taken for a flag was a very fine red sail."],
            ["The porter remembered putting it up there while he swept the platform. Then he had quite forgotten it.",
             "Next time, I'll ask what a thing is before I decide what it's for.",
             "The little boy came back just in time. He thanked the porter and gave Edward a splendid salute.",
             "The station clock was wound at last. That afternoon a little boat with a red sail won second prize."],
            ["A week later there was another flag beside the clock. Edward stopped and looked at it very carefully.",
             "Is that to remind you to wind the clock? Or is there another regatta today?",
             "Neither, laughed the porter. It was a picture from the little boy, with a message written underneath.",
             "Thank you for looking up, it said. And every time Edward passed that clock, he did."]
        ];
        return Repair(new("The Red Sail","A lost parcel and an unusual flag give Edward a puzzle.",
            "Ask before jumping to conclusions.",[], lines.Select((group,i)=>new Scene(
            new[]{"Knapford","Dryaw","Elsbridge","Knapford","Knapford","Knapford"}[i],i<3?"morning":"noon","sunny",
            group.Select((text,j)=>new Beat(j==(i==0?2:1)?"edward":"narrator",text,j==1?"surprised":"happy","warm",
                "edward",j==0?"arrive":j==3?"depart":"wait",Shots[j],"quiet","none",9)).ToArray())).ToArray()));
    }
}
