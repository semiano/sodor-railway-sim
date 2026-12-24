using Godot;
using SodorSim.Core;
using SodorSim.Episodes;
using System.Collections.Concurrent;
using System.Diagnostics;
using Path = System.IO.Path;

namespace Branchworks;

public partial class EpisodeStudio : Node
{
    readonly string[] args=OS.GetCmdlineUserArgs();
    readonly ConcurrentQueue<Update> updates=new();
    readonly SystemFont serif=new() { FontNames=["Georgia","Cambria","Times New Roman"],FontWeight=700 };
    const string Cream="fff1cd",Gold="efc780",Green="103936",Dark="0b2b2b",Red="963e30";
    string root="", library="";
    Production production=null!;
    CancellationTokenSource? cancel;
    Task<Episode>? writing;
    Task<int>? docker;
    CanvasLayer page=null!;
    Label status=null!;
    Main? live;
    int offset;
    bool cli;
    string? Option(string flag)
    {
        int i=Array.IndexOf(args,flag);
        return i>=0 && i+1<args.Length && !args[i+1].StartsWith("--")?args[i+1]:null;
    }
    public override void _Ready()
    {
        root=Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"),".."));
        library=System.Environment.GetEnvironmentVariable("SODOR_EPISODES") ?? ProjectSettings.GlobalizePath("user://episodes");
        production=new(root,library);
        cli=args.Contains("--generate-episode") || args.Contains("--export-episode") || args.Contains("--capture-ui");
        if(args.Contains("--generate-episode")) Generate(Option("--generate-episode")??"","",args.Contains("--demo"));
        else if(Option("--export-episode") is string id) Play(Library.Load(library,id),true);
        else if(args.Any(a=>a is "--live" or "--server" or "--test-pause" or "--benchmark" or "--site" or "--screenshot" or "--record")) Live(Option("--server"));
        else if(args.Contains("--library") || args.Contains("--capture-ui")) Browse();
        else Home();
    }
    T Place<T>(T node,float x,float y,float w,float h,Node? parent=null) where T:Control
    {
        (parent??page).AddChild(node);
        node.Position=new(x,y);
        node.Size=new(w,h);
        return node;
    }
    ColorRect Panel(float x,float y,float w,float h,string colour,Node? parent=null) =>
        Place(new ColorRect { Color=new(colour),MouseFilter=Control.MouseFilterEnum.Ignore },x,y,w,h,parent);
    Label Text(string value,float x,float y,float w,float h,int size,bool heading=false,bool centre=false,string colour=Cream,Node? parent=null)
    {
        var label=new Label { Size=new(w,h),ClipText=true,VerticalAlignment=VerticalAlignment.Center,AutowrapMode=TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment=centre?HorizontalAlignment.Center:HorizontalAlignment.Left,MouseFilter=Control.MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size",size);
        label.AddThemeColorOverride("font_color",new(colour));
        if(heading) label.AddThemeFontOverride("font",serif);
        Place(label,x,y,w,h,parent);
        label.Text=value;
        return label;
    }
    Button Button(string value,float x,float y,float w,Action click,string colour="27554e",Node? parent=null)
    {
        var button=Place(new Button { Text=value,FocusMode=Control.FocusModeEnum.None },x,y,w,53,parent);
        button.AddThemeFontSizeOverride("font_size",21);
        button.AddThemeColorOverride("font_color",new(Cream));
        foreach(string state in new[]{"normal","hover","pressed"})
        {
            var style=new StyleBoxFlat { BgColor=new(state=="normal"?colour:state=="hover"?"497b6c":"173432") };
            style.SetCornerRadiusAll(7);
            button.AddThemeStyleboxOverride(state,style);
        }
        button.Pressed+=click;
        return button;
    }
    void Reset()
    {
        if(page!=null) { page.Visible=false; page.QueueFree(); }
        page=new() { Layer=5 };
        AddChild(page);
    }
    void Heading(string title,Action? back=null)
    {
        Reset();
        Panel(0,0,1600,900,Dark);
        Panel(0,0,1600,9,Gold);
        Text("B R A N C H W O R K S     /     S O D O R    R A I L W A Y",72,36,950,35,18,false,false,Gold);
        Text(title,68,77,1180,84,56,true);
        Panel(72,181,1456,2,"ad9668");
        if(back!=null) Button("‹   Back",1356,80,172,back);
        status=Text("",73,824,1150,56,21,false,false,Gold);
    }
    void Home()
    {
        Heading("The Island Railway");
        Panel(72,230,900,520,Green);
        Panel(1000,230,528,520,"412f2a");
        Text("01    /    THE PICTURE HOUSE",116,274,770,50,21,false,false,Gold);
        Text("Episodes",112,340,810,110,76,true);
        Text("Watch a short railway adventure, or give the studio an idea for the next one.",118,462,732,100,28);
        Button("Open library",117,625,290,Browse,Red);
        Button("+   New episode",430,625,268,NewEpisode);
        Text("02    /    THE SIGNAL BOX",1046,274,440,50,21,false,false,Gold);
        Text("Live Sodor",1042,340,460,110,53,true);
        Text("Explore the railway in real time. The shared server stays off until you start it.",1046,458,425,125,24);
        Button("Live options   ›",1046,625,290,LiveOptions,Red);
        status.Text="F1   Help      ·      F3   Classic / Plain during playback      ·      F11   Fullscreen";
        Button("Help",1358,819,170,Help);
    }
    void Help()
    {
        Heading("Viewer’s guide",Home);
        Text("Episodes use local recordings. No connection is needed to watch. Export saves an MP4 beside the episode. During export keep this window visible and do not resize it.",80,225,1330,145,28);
        Text("Space   Play / pause       ←  →   Seek five seconds       C   Captions\nF3   Classic / Plain       F11   Fullscreen       Esc   Library or cancel export\n\nLive Sodor     F1   Camera help        Esc   Settings and return to studio",80,400,1400,230,28);
        Text("Library: "+library,80,695,1400,110,22,false,false,Gold);
    }
    void LiveOptions()
    {
        Heading("Live Sodor",Home);
        Text("The shared broadcast needs a running server. Connecting does not start it. Standalone runs only on this computer.",78,235,1260,150,31);
        Button("Standalone",78,430,300,()=>Live(""));
        Button("Connect to server",406,430,320,()=>Live(System.Environment.GetEnvironmentVariable("SODOR_SERVER")??"ws://localhost:8080/ws"));
        Button("Start local server…",758,430,330,()=>
        {
            var confirm=new ConfirmationDialog { DialogText="Start Docker Compose and resume the persistent railway?",Title="Live Sodor" };
            page.AddChild(confirm);
            confirm.Confirmed+=()=>
            {
                status.Text="Starting local server…";
                docker=Task.Run(()=>
                {
                    using var process=Process.Start(new ProcessStartInfo("docker","compose up -d") { WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true })!;
                    process.WaitForExit();
                    return process.ExitCode;
                });
            };
            confirm.PopupCentered();
        },Red);
    }
    void Live(string? endpoint)
    {
        if(page!=null) page.Visible=false;
        live=new Main { LiveServer=endpoint };
        live.Leave=()=>{ live.QueueFree(); live=null; Home(); };
        AddChild(live);
    }
    static string Clock(double seconds)=>TimeSpan.FromSeconds(Math.Round(seconds)).ToString(@"mm\:ss");
    static string NameOf(string id)=>System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(id.Replace('_',' '));
    string Folder(Episode e)=>Path.Combine(library,e.Id);
    void Browse()
    {
        Heading("Episode library",Home);
        Button("+   New episode",1060,80,270,NewEpisode,Red);
        var episodes=Library.Browse(library);
        if(offset>=episodes.Length) offset=0;
        if(episodes.Length==0) Text("The first reel is yours. Choose New episode to begin.",80,288,1410,120,34,true,true);
        int i=0;
        foreach(var episode in episodes.Skip(offset).Take(2))
        {
            int y=215+i++*295;
            Panel(72,y,1456,273,Green);
            var thumb=Path.Combine(Folder(episode),"title.png");
            if(File.Exists(thumb))
            {
                using var image=Image.LoadFromFile(thumb);
                Place(new TextureRect { Texture=ImageTexture.CreateFromImage(image),ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize },94,y+23,402,226);
            }
            else Text("BRANCHWORKS\n"+episode.Script.Title,94,y+22,402,224,27,true,true,Gold);
            Text(episode.Script.Title,528,y+14,961,58,34,true);
            string cast=string.Join("  ·  ",episode.Script.Cast.Where(c=>c!="narrator").Select(NameOf));
            string badge=File.Exists(Path.Combine(Folder(episode),"episode.mp4"))?"     •     MP4":"";
            Text($"{episode.Date.LocalDateTime:d MMM yyyy}     /     {Clock(episode.Duration)}     /     {cast}     /     ${episode.CostUsd:F4}{badge}",530,y+76,980,34,19,false,false,Gold);
            Text(episode.Script.Synopsis,530,y+110,948,82,21);
            Button("▶   Watch",530,y+199,179,()=>Play(episode),Red);
            Button("Export MP4",727,y+199,190,()=>Play(episode,true));
            Button("Details",935,y+199,157,()=>Details(episode));
            Button("Delete…",1310,y+199,178,()=>
            {
                var confirm=new ConfirmationDialog { DialogText=$"Permanently delete “{episode.Script.Title}” and its export?",Title="Delete episode" };
                page.AddChild(confirm);
                confirm.Confirmed+=()=>{Directory.Delete(Folder(episode),true);Browse();};
                confirm.PopupCentered();
            });
        }
        status.Text=$"{episodes.Length} local episode{(episodes.Length==1?"":"s")}    ·    Open Details for the package folder";
        if(offset>0) Button("Previous",1180,822,160,()=>{offset-=2;Browse();});
        if(offset+2<episodes.Length) Button("Next",1357,822,170,()=>{offset+=2;Browse();});
    }
    void Details(Episode episode)
    {
        Heading("Episode details",Browse);
        Text(episode.Script.Title,80,213,1420,87,43,true);
        Text(episode.Script.Synopsis,80,310,1360,108,28);
        Text(episode.Script.Moral,80,430,1380,94,28,true,false,Gold);
        string origin=episode.Model=="offline"?"Offline demo · Silent captions":"Generated with AI · Original synthetic voices";
        Text($"{string.Join(" · ",episode.Script.Cast.Select(NameOf))}\n{episode.Script.Scenes.Length} scenes     /     {Clock(episode.Duration)}     /     ${episode.CostUsd:F6}     /     {episode.Model}\n{origin}     /     Package v{episode.Version}",80,544,1390,141,23);
        Button("Watch",80,725,210,()=>Play(episode),Red);
        Button("Open folder",310,725,225,()=>OS.ShellOpen(Folder(episode)));
    }
    void NewEpisode()
    {
        Heading("New episode",Browse);
        Text("Story idea   /   optional",80,218,800,65,31,true);
        var idea=Place(new LineEdit { PlaceholderText="A missing parcel, a misty platform… or leave it to the storyteller.",MaxLength=600 },80,300,1420,74);
        idea.AddThemeFontSizeOverride("font_size",24);
        Text("Lead vehicle",80,409,470,60,28,true);
        var lead=Place(new OptionButton(),80,478,460,62);
        lead.AddThemeFontSizeOverride("font_size",23);
        lead.AddItem("Studio choice");
        foreach(var id in Stories.Vehicles) lead.AddItem(NameOf(id));
        Text("About five minutes   ·   Estimated $0.10–$0.35   ·   Hard limit $2.00\nWriting and recording use OpenAI. At the limit, remaining lines use captions.",80,557,1420,123,24,false,false,Gold);
        if(production.Available)
            Button("Create episode",80,713,295,()=>Generate(idea.Text,lead.Selected<=0?"":Stories.Vehicles[lead.Selected-1],false),Red);
        else status.Text="No OpenAI key found. The offline demo uses a fixed story and silent captions.";
        Button("Offline demo   /   captions only",415,713,404,()=>Generate("","",true));
    }
    void Generate(string idea,string lead,bool demo)
    {
        Heading("In production");
        Text("The recording light is on",78,320,1380,130,56,true);
        Button("Cancel",80,570,210,()=>cancel?.Cancel(),Red);
        cancel=new();
        writing=Task.Run(()=>production.Make(idea,lead,demo,updates.Enqueue,cancel.Token));
    }
    public override void _Process(double delta)
    {
        if(docker is { IsCompleted:true })
        {
            status.Text=docker.IsCompletedSuccessfully && docker.Result==0?"Server started. Select Connect.":"Docker unavailable. Check Docker Desktop.";
            docker=null;
        }
        while(updates.TryDequeue(out var update))
        {
            status.Text=$"{update.Message}     /     ${update.Cost:F6} committed or reserved";
            GD.Print(status.Text);
        }
        try
        {
            if(writing is { IsCompleted:true })
            {
                var task=writing;
                writing=null;
                var episode=task.GetAwaiter().GetResult();
                GD.Print($"Episode {episode.Id} {episode.Duration:F1}s ${episode.CostUsd:F6} {library}");
                if(DisplayServer.GetName()=="headless") { GetTree().Quit(); return; }
                Play(episode,thumbnail:true);
            }
            Tick(delta);
        }
        catch(Exception ex)
        {
            string message=ex switch
            {
                OperationCanceledException=>"Production cancelled.",
                System.ComponentModel.Win32Exception=>"FFmpeg not found. Install ffmpeg on PATH or set SODOR_FFMPEG.",
                HttpRequestException http=>$"Recording service unavailable ({http.StatusCode}). Check your connection and account.",
                _=>$"Studio error: {ex.GetType().Name}. Check the episode files and available disk space."
            };
            GD.Print(message);
            if(cli) { GetTree().Quit(1);return; }
            StopFilm();
            status.Text=message;
        }
    }
    public override void _ExitTree() { cancel?.Cancel(); movie?.Dispose(); }
}
