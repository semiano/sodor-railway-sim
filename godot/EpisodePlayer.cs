using Godot;
using SodorSim.Core;
using SodorSim.Episodes;
using Path=System.IO.Path;

namespace Branchworks;

public partial class EpisodeStudio
{
    FilmSet? stage;
    Node3D scenery=null!;
    Episode film=null!;
    Beat[] lines=[];
    AudioStreamPlayer playback=null!;
    Movie? movie;
    Control title=null!,credits=null!,controls=null!,subtitle=null!;
    Label caption=null!,clock=null!;
    HSlider bar=null!;
    Button toggle=null!;
    double time;
    bool exporting,thumbnailOnly,paused,captions=true;
    int frame,warmup,uiStep,uiFrames,exportWidth,exportHeight;
    float volume=.84f;
    void Play(Episode episode,bool export=false,bool thumbnail=false)
    {
        Reset();
        film=episode;
        lines=film.Script.Lines().ToArray();
        frame=0;
        warmup=5;
        time=0;
        paused=false;
        exporting=export;
        thumbnailOnly=thumbnail;
        scenery=new();
        AddChild(scenery);
        stage=new(scenery,new Railway(root),episode);
        title=Place(new Control(),0,0,1600,900);
        Panel(0,0,1600,900,"0d273326",title);
        Panel(235,100,1130,260,"0c2d31d9",title);
        Panel(235,100,1130,4,Gold,title);
        Text("B R A N C H W O R K S     P R E S E N T S",255,129,1090,46,21,false,true,Gold,title);
        Text(film.Script.Title,260,173,1080,160,52,true,true,Cream,title);
        credits=Place(new Control(),0,0,1600,900);
        Panel(0,0,1600,900,"0b2b2be5",credits);
        Text("The End",120,123,1360,155,91,true,true,Cream,credits);
        Panel(532,313,536,3,Gold,credits);
        Text("Written by the Sodor Episode Studio",95,357,1410,72,38,true,true,Cream,credits);
        Text("VOICES     /     "+string.Join("   ·   ",film.Script.Cast.Select(NameOf)),110,466,1380,125,27,false,true,Gold,credits);
        Text(film.Model=="offline"?"Offline demo   ·   Silent captions":"Generated with AI   ·   Original synthetic voices",100,650,1400,74,24,false,true,Cream,credits);
        subtitle=Place(new Control(),0,0,1600,900);
        Panel(168,662,1264,109,"0d2225e5",subtitle);
        caption=Text("",189,666,1223,98,27,false,true,Cream,subtitle);
        controls=Place(new Control(),0,0,1600,900);
        controls.MouseFilter=Control.MouseFilterEnum.Ignore;
        controls.Visible=!(export || thumbnail);
        Panel(0,786,1600,114,"0b2728f5",controls);
        bar=Place(new HSlider { MaxValue=film.Duration,Step=.01 },37,792,1526,29,controls);
        bar.ValueChanged+=Seek;
        foreach(var cue in film.Timeline.DistinctBy(c=>c.Scene))
            Panel(45+(float)(1510*cue.Start/film.Duration),792,3,12,Gold,controls);
        Button("‹   Library",36,831,165,StopFilm,Green,controls);
        toggle=Button("Pause",215,831,145,Pause,Red,controls);
        clock=Text("",383,829,240,57,22,false,false,Cream,controls);
        Button("Captions   C",850,831,179,()=>{captions=!captions;DrawFilm();},Green,controls);
        Text("Volume",1051,831,102,53,21,false,false,Gold,controls);
        var slider=Place(new HSlider { MaxValue=1,Step=.01,Value=volume },1149,839,179,39,controls);
        slider.ValueChanged+=v=>{ volume=(float)v; playback.VolumeDb=Mathf.LinearToDb(volume); };
        Button("Fullscreen",1360,831,203,Fullscreen,Green,controls);
        playback=new() { VolumeDb=Mathf.LinearToDb(volume) };
        scenery.AddChild(playback);
        if(!export && !thumbnail) playback.Stream=AudioStreamWav.LoadFromFile(Path.Combine(Folder(film),"mix.wav"));
        DrawFilm();
    }
    void DrawFilm()
    {
        stage!.Draw(time);
        title.Visible=time<Choreography.Title;
        credits.Visible=time>=film.Duration-Choreography.Credits;
        var cue=film.At(time);
        var beat=lines[cue.Line];
        subtitle.Visible=!title.Visible && !credits.Visible && ((!exporting && captions) || cue.Mouth.Length==0);
        caption.Text=$"{NameOf(beat.Speaker)}:  {beat.Text}";
        clock.Text=$"{Clock(time)}  /  {Clock(film.Duration)}";
        bar.SetValueNoSignal(time);
    }
    void Seek(double position)
    {
        time=Math.Clamp(position,0,film.Duration-.02);
        playback.Play((float)time);
        playback.StreamPaused=paused;
        DrawFilm();
    }
    void Pause()
    {
        paused=!paused;
        playback.StreamPaused=paused;
        toggle.Text=paused?"Play":"Pause";
    }
    void StopFilm()
    {
        movie?.Dispose();
        movie=null;
        if(stage!=null) { playback.Stop(); scenery.QueueFree(); stage=null; }
        DisplayServer.WindowSetTitle("Branchworks | Episode Studio");
        Browse();
    }
    void Tick(double delta)
    {
        if(Option("--capture-ui") is string dest && ++uiFrames%18==0)
        {
            Directory.CreateDirectory(dest);
            using var snap=GetViewport().GetTexture().GetImage();
            snap.SavePng(Path.Combine(dest,"ui_"+new[]{"library","main","new","player"}[uiStep]+".png"));
            switch(uiStep++)
            {
                case 0: Home();break;
                case 1: NewEpisode();break;
                case 2: Play(Library.Browse(library)[0]);Seek(34);Pause();break;
                default:GetTree().Quit();break;
            }
            return;
        }
        if(stage==null) return;
        if(warmup>0)
        {
            if(--warmup>0) return;
            if(exporting || thumbnailOnly)
            {
                using var picture=GetViewport().GetTexture().GetImage();
                picture.SavePng(Path.Combine(Folder(film),"title.png"));
                if(thumbnailOnly)
                {
                    if(cli) GetTree().Quit(); else StopFilm();
                    return;
                }
                exportWidth=picture.GetWidth() & ~1;
                exportHeight=picture.GetHeight() & ~1;
                movie=new(root,Folder(film),exportWidth,exportHeight);
            }
            else if(!paused) playback.Play((float)time);
        }
        if(exporting)
        {
            using var image=GetViewport().GetTexture().GetImage();
            if(image.GetWidth()!=exportWidth || image.GetHeight()!=exportHeight)
                image.Resize(exportWidth,exportHeight);
            movie!.Write(image);
            time=++frame/(double)Movie.Fps;
            if(frame%125==0) DisplayServer.WindowSetTitle($"Exporting {time/film.Duration:P0} — Esc to cancel");
            if(time>=film.Duration)
            {
                movie.Finish();
                movie.Dispose();movie=null;
                GD.Print("Export complete: "+Folder(film));
                if(cli) GetTree().Quit(); else StopFilm();
                return;
            }
        }
        else
        {
            if(paused) return;
            time=playback.Playing?playback.GetPlaybackPosition()+AudioServer.GetTimeSinceLastMix():time+delta;
            if(time>=film.Duration) { StopFilm();return; }
        }
        DrawFilm();
    }
    static void Fullscreen()=>DisplayServer.WindowSetMode(DisplayServer.WindowGetMode()==DisplayServer.WindowMode.Fullscreen?
        DisplayServer.WindowMode.Windowed:DisplayServer.WindowMode.Fullscreen);
    public override void _UnhandledInput(InputEvent e)
    {
        if(live!=null || e is not InputEventKey { Pressed:true,Echo:false } key) return;
        if(key.Keycode==Key.Escape && writing!=null) { cancel?.Cancel();return; }
        if(key.Keycode==Key.Escape && stage!=null) { StopFilm();return; }
        if(writing!=null || (stage!=null && (exporting || thumbnailOnly))) return;
        if(key.Keycode==Key.F11) Fullscreen();
        if(stage==null)
        {
            if(key.Keycode==Key.F1) Help();
            if(key.Keycode==Key.Escape) Home();
            return;
        }
        switch(key.Keycode)
        {
            case Key.Space:Pause();break;
            case Key.Left:Seek(time-5);break;
            case Key.Right:Seek(time+5);break;
            case Key.C:captions=!captions;DrawFilm();break;
            case Key.F3:stage.ToggleLook();DrawFilm();break;
        }
    }
}
