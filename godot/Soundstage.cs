using Godot;
using SodorSim.Core;
using System.Net.Http;
using Point = SodorSim.Core.Point;

namespace Branchworks;

// All source waves are original, generated once in memory. Time in seconds.
static class Foley
{
    const int Rate = 22050;
    static double Tone(double hz, double t) => Math.Sin(Math.Tau * hz * t);
    static AudioStreamWav Wave(double seconds, Func<double, double> sample, bool loop = false)
    {
        int count = (int)(Rate * seconds);
        byte[] bytes = new byte[count * 2];
        for (int i = 0; i < count; i++)
        {
            double envelope = Math.Min(1, Math.Min(i, count - i) / 180d);
            short x = (short)(Math.Clamp(sample(i / (double)Rate), -1, 1) * envelope * 30000);
            bytes[2 * i] = (byte)x;
            bytes[2 * i + 1] = (byte)(x >> 8);
        }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Data = bytes,
            LoopMode = loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled, LoopEnd = count };
    }
    public static AudioStreamWav Effect(string kind)
    {
        var rng = new Random(751);
        double low = 0;
        double Noise(double damp = .15) => low += damp * (2 * rng.NextDouble() - 1 - low);
        static double Bell(double f, double t) => .45 * Tone(f,t) + .26 * Tone(f*2.02,t) + .13 * Tone(f*3.17,t);
        static double Knock(double t) => t < 0 ? 0 : Math.Exp(-t * 48) * (.6 * Tone(108,t) + .29 * Tone(381,t));
        return kind switch
        {
            "puff" => Wave(.24,t => (Noise(.23) * 1.6 + .15 * Tone(68,t)) * Math.Exp(-13*t)),
            "joint" => Wave(.22,t => Knock(t) + Knock(t-.087) * .76),
            "clank" => Wave(.83,t => Knock(t) + Knock(t-.14) + Bell(433,t) * Math.Exp(-7*t) + Noise(.6)*Math.Exp(-21*t)),
            "squeal" => Wave(1.4,t => (.23*Tone(1439,t) + .16*Tone(1466,t) + Noise()*.6)*Math.Sin(Math.PI*t/1.4)),
            "vent" => Wave(1.5,t => Noise(.72)*.45,true),
            "feed" => Wave(1.6,t => Noise(.26)*(.35+.23*Tone(8,t))+.035*Tone(834,t),true),
            "motor" => Wave(2,t => (.35*Tone(46,t)+.19*Tone(92,t)+.14*Tone(138,t)+Noise(.06))*(.8+.2*Tone(13,t)),true),
            "bell" => Wave(.72,t => Bell(874,t)*Math.Exp(-4*t),true),
            "crusher" => Wave(4,t => Noise(.07)*1.7 + Noise(.26)*Math.Exp(-32*(t%.37)) + Knock(t%.62),true),
            "water" => Wave(5,t => Noise(.14)*(.55+.42*Tone(.4,t)),true),
            "wind" => Wave(7,t => Noise(.02)*(1+.42*Tone(.27,t)),true),
            "birds" => Wave(12,t => t%4 < .68 ? Math.Sin(Math.PI*(t%.17)/.17)*Tone(2110+670*(t%.17),t%.17)*.24 : 0,true),
            "gulls" => Wave(9,t => t<1.5 ? .26*Tone(874-130*t,t)*Math.Sin(Math.PI*t/1.5) : 0,true),
            "diesel" => Wave(1,t => Bell(221,t)*.6+Bell(279,t)*.45),
            "bertie" => Wave(.74,t => t is >.26 and <.38 ? 0 : Bell(405,t)*.68+Bell(511,t)*.37),
            _ => Whistle(kind)
        };
    }
    static AudioStreamWav Whistle(string id)
    {
        double f = id switch { "percy" => 704, "edward" => 335, "toby" => 465, _ => 552 };
        double overtone = id switch { "toby" => 1.25, "percy" => 2.01, "edward" => 1.49, _ => 1.99 };
        return Wave(1.58,t => (.43*Tone(f,t)+.21*Tone(f*overtone,t)+.12*Tone(f*1.013,t)) *
            Math.Clamp(Math.Min(t*9, (1.58-t)*3),0,1));
    }
    public static AudioStreamWav Music()
    {
        // Eight bars of lilting 6/8, plucked bass under a soft reed and bell answering figure.
        int[] tune = [71,74,0,78,76,0, 73,0,69,66,0,0, 67,71,74,76,0,74, 73,0,0,69,0,0,
                      66,69,0,73,74,78, 79,0,76,71,0,0, 74,73,69,67,0,64, 66,0,0,62,0,0];
        int[] roots = [43,45,40,45,42,43,45,38];
        double F(int note) => 440*Math.Pow(2,(note-69)/12d);
        return Wave(16,t =>
        {
            int n = Math.Min(47,(int)(t*3));
            double a = t - n/3d, beat = t % 1;
            double f = F(tune[n]);
            double reed = tune[n] == 0 ? 0 : (.31*Tone(f,a)+.05*Tone(3*f,a)+.07*Tone(f*2.01,a)) *
                Math.Min(1,a*42)*Math.Exp(-7*a)*Math.Min(1,(1d/3-a)*40);
            double bass = F(roots[n/6]+(n%6>=3 ? 7 : 0));
            return reed + (.33*Tone(bass,beat)+.12*Tone(2*bass,beat))*Math.Exp(-4*beat);
        },true);
    }
}

sealed class Soundstage
{
    public static readonly string[] Buses = ["Master","Voice","Music","SFX","Ambience"];
    readonly float[] volumes = [82,100,28,78,62];
    readonly Dictionary<string,AudioStreamWav> sounds = [];
    readonly Dictionary<(string,string),AudioStreamPlayer3D> players = [];
    readonly Dictionary<string,VehicleState> previous = [];
    readonly Node3D parent;
    readonly bool silent = DisplayServer.GetName()=="headless";
    readonly Railway rail;
    readonly AudioStreamPlayer voice = new() { Bus = "Voice" };
    readonly AudioStreamPlayer music = new() { Stream = Foley.Music(), Bus = "Music", VolumeDb = -7 };
    bool paused;
    static readonly System.Net.Http.HttpClient client = new() { Timeout = TimeSpan.FromSeconds(5) };
    Task<byte[]?>? loading;
    Commentary? waiting;
    public Commentary? Speaking { get; private set; }
    double remaining, gap;
    float duck;
    long lastEvent = -1;
    AudioEffectRecord? recorder;
    readonly string? path;
    double recorded;
    readonly int recordSeconds;
    public bool Muted { get; private set; }
    public float Volume(int i) => volumes[i];
    public void Volume(int i, float v) { volumes[i] = v; Mix(); }
    public void Mute() { Muted = !Muted; AudioServer.SetBusMute(0,Muted); }
    void Mix()
    {
        for (int i=0;i<Buses.Length;i++)
            AudioServer.SetBusVolumeDb(AudioServer.GetBusIndex(Buses[i]),Mathf.LinearToDb(Math.Max(.00001f,volumes[i]/100)) -
                duck * (i == 2 ? 13 : i == 3 ? 7 : 0));
    }
    public Soundstage(Node3D parent, Railway rail, string? record)
    {
        this.parent = parent;
        this.rail = rail;
        foreach (var bus in Buses.Skip(1))
        {
            AudioServer.AddBus();
            AudioServer.SetBusName(AudioServer.BusCount-1,bus);
        }
        AudioServer.AddBusEffect(0,new AudioEffectHardLimiter { CeilingDb = -1.5f });
        Mix();
        parent.AddChild(voice);
        voice.Bus = "Voice";
        parent.AddChild(music);
        music.Bus = "Music";
        if (!silent) music.Play();
        foreach (var d in rail.Schedule.Districts)
        {
            Player(d.Engine,d.Engine);
            Player(d.Engine,"joint");
        }
        GD.Print($"Sound: {string.Join(", ",Buses)}; {players.Count} initial 3D players, {rail.Schedule.Districts.Length} drivers");
        if (record != null)
        {
            var args = OS.GetCmdlineUserArgs();
            int index = Array.IndexOf(args,"--record-seconds");
            recordSeconds = index >= 0 && index+1 < args.Length && int.TryParse(args[index+1], out var seconds)
                ? Math.Clamp(seconds,1,180) : 20;
            path = record;
            recorder = new();
            AudioServer.AddBusEffect(0,recorder);
            recorder.SetRecordingActive(true);
        }
    }
    AudioStreamPlayer3D Player(string id,string kind,bool ambient=false)
    {
        if (players.TryGetValue((id,kind),out var p)) return p;
        if (!sounds.ContainsKey(kind)) sounds[kind] = Foley.Effect(kind);
        p = new AudioStreamPlayer3D { Stream = sounds[kind], Bus = ambient ? "Ambience" : "SFX",
            MaxDistance = ambient ? 380 : 245, UnitSize = ambient ? 52 : 23, MaxDb = -4, MaxPolyphony = 4 };
        parent.AddChild(p);
        return players[(id,kind)] = p;
    }
    void Loop(string id,string kind,Vector3 pos,float db,bool active=true,bool ambient=false,float pitch=1)
    {
        var p = Player(id,kind,ambient);
        p.Position=pos; p.VolumeDb=db; p.PitchScale=pitch;
        if (!silent && active && !p.Playing) p.Play();
        if (!active && p.Playing) p.Stop();
    }
    static async Task<byte[]?> Download(Uri uri)
    {
        try { return await client.GetByteArrayAsync(uri); }
        catch (Exception) { return null; }
    }
    // TTS can add a second of room tone on either end. Keep breaths inside the line,
    // but don't let encoder padding turn a cut-in into a conspicuous pause.
    static AudioStream Tighten(AudioStreamMP3 clip)
    {
        int hz = (int)AudioServer.GetMixRate(), block = hz / 100;
        if (clip.GetLength() is <= 0 or > 24) return clip;
        using var decoder = clip.InstantiatePlayback();
        decoder.Start();
        var frames = decoder.MixAudio(1, (int)(clip.GetLength()*hz) + block);
        decoder.Stop();
        int start = frames.Length, end = 0;
        for (int i = 0; i + block <= frames.Length; i += block)
        {
            double power = 0;
            for (int j = i; j < i + block; j++) power += frames[j].LengthSquared();
            if (power < block * .00002) continue;
            start = Math.Min(start, i);
            end = i + block;
        }
        if (end <= start) return clip;
        start = Math.Max(0, start - 4*block);
        end = Math.Min(frames.Length, end + 5*block);
        var pcm = new byte[(end-start)*2];
        for (int i = start; i < end; i++)
        {
            var sample = (short)(Math.Clamp((frames[i].X + frames[i].Y)*.5f, -1, 1)*32767);
            System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan((i-start)*2), sample);
        }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = hz, Data = pcm };
    }
    void CommentaryAudio(double dt,IWorldSource source,bool enabled)
    {
        if (!source.Watching || paused)
        {
            voice.Stop(); Speaking = waiting = null; loading = null; source.Lines.Clear();
            remaining = gap = 0;
        }
        if (!enabled && voice.Playing) voice.Stop();
        remaining -= dt;
        if (!voice.Playing && remaining <= 0) Speaking = null;
        if (waiting == null && source.Lines.TryDequeue(out waiting))
        {
            gap = waiting.GapMs / 1000d;
            if (enabled && source.AudioBase != null && waiting.AudioUrl is string url &&
                url.StartsWith("/api/audio/") && Uri.TryCreate(source.AudioBase,url,out var uri))
                loading = Download(uri);
        }
        if (Speaking == null && waiting != null && (gap -= dt) <= 0 && loading is not { IsCompleted:false })
        {
            Speaking = waiting;
            remaining = waiting.Duration;
            if (enabled && loading?.Result is { Length: > 512 } bytes)
            {
                var stream = Tighten(new AudioStreamMP3 { Data=bytes });
                voice.Stream = stream;
                remaining = stream.GetLength();
                if (!silent) voice.Play();
                GD.Print($"Voice #{waiting.Sequence} {waiting.Speaker}: downloaded {bytes.Length} bytes, {(silent?"decoded":"playing")} {remaining:F3}s at {Time.GetTicksMsec()} ms");
            }
            waiting = null; loading = null;
        }
        duck = Mathf.MoveToward(duck,voice.Playing ? 1 : 0,(float)dt*(voice.Playing ? 9 : 2));
        Mix();
    }
    public void Update(Snapshot s,Point origin,Point eye,double dt,IWorldSource source,bool enabled)
    {
        if (s.Paused != paused)
        {
            paused = music.StreamPaused = s.Paused;
            foreach (var player in players.Values) player.StreamPaused = paused;
        }
        CommentaryAudio(dt,source,enabled);
        if (paused) return;
        foreach (var v in s.Vehicles.Where(v=>v.Id==v.Consist))
        {
            var pos = (v.Position-origin).Vec();
            var old = previous.GetValueOrDefault(v.Id,v);
            previous[v.Id] = v;
            bool Passed(double spacing) => Math.Floor(old.WheelTravel/spacing)!=Math.Floor(v.WheelTravel/spacing);
            void Hit(string kind,float db,float pitch=1)
            {
                var p = Player(v.Id,kind);
                p.Position=pos; p.VolumeDb=db; p.PitchScale=pitch; if (!silent) p.Play();
            }
            if (v.Kind!="road" && Passed(12)) Hit("joint",-10, .84f + (float)v.Speed*.026f);
            if (old.Speed>2 && v.Speed<=2) Hit("squeal",-14);
            if (v.Steam is SteamState steam)
            {
                if (Passed(Math.PI*rail.Roster[v.Id].Wheel/4) && steam.ExhaustRate>.001)
                    Hit("puff",-19+13*(float)steam.Regulator,1+(float)v.Speed*.025f);
                Loop(v.Id,"vent",pos,-17,steam.Vent>.01);
                Loop(v.Id,"feed",pos,-14,steam.Inject);
            }
            else Loop(v.Id,"motor",pos,-12,true,false,(v.Id=="bertie" ? 1.4f : .82f)+(float)v.Speed*.05f);
            foreach (var e in s.Events.Where(e=>e.Tick>lastEvent && e.Text.Contains(v.Name) && s.SimTime-e.Tick*Simulation.Dt<1.5))
            {
                if (e.Kind is "bump" or "coupling" or "drop") Hit("clank",-6);
                if (e.Kind is "race" or "departure") Hit(v.Id,-10);
            }
        }
        if (s.Events.Length>0) lastEvent=s.Events[^1].Tick;
        Vector3 At(string id) => (rail.Route.Nodes.First(n=>n.Id==id).Position-origin).Vec();
        foreach (var g in s.Crossings) Loop(g.Id,"bell",At(g.Id),-11,g.Closed,true);
        Loop("quarry","crusher",At("Quarry"),-7,true,true);
        Loop("port","water",At("Harbour"),-7,true,true);
        Loop("port","gulls",At("Harbour"),-13,true,true);
        Loop("field","wind",(eye-origin).Vec()+new Vector3(15,0,10),-9,true,true);
        Loop("field","birds",(eye-origin).Vec()+new Vector3(-20,1,8),-13,true,true);
        if (recorder != null && (recorded+=dt)>=recordSeconds)
        {
            recorder.SetRecordingActive(false);
            GD.Print($"Master recording: {recorder.GetRecording().SaveToWav(path)}");
            recorder=null;
            if (!OS.GetCmdlineUserArgs().Contains("--keep-viewing")) parent.GetTree().Quit();
        }
    }
}
