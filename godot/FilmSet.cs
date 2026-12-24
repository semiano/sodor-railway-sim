using Godot;
using SodorSim.Core;
using SodorSim.Episodes;
using Environment=Godot.Environment;

namespace Branchworks;

sealed class FilmSet
{
    readonly Node3D parent;
    readonly Railway rail;
    readonly Scenery set;
    readonly ModelLens lens;
    readonly Dictionary<string,RollingView> models=[];
    readonly Camera3D camera=new() { Near=.08f, Far=1650 };
    readonly DirectionalLight3D sun=new() { ShadowEnabled=true };
    readonly WorldEnvironment sky=new();
    readonly GateState[] gates;
    readonly PlatformProps props;
    readonly Episode film;
    readonly Beat[] lines;
    readonly Node3D[] wisps=new Node3D[9];
    int scene=-1;
    Point origin;
    public FilmSet(Node3D parent,Railway rail,Episode film)
    {
        this.parent=parent;
        this.film=film;
        this.rail=rail;
        lines=film.Script.Lines().ToArray();
        props=new(parent,film);
        gates=rail.Route.Crossings.Select(c=>new GateState(c.Id,null,true)).ToArray();
        sky.Environment=new Environment
        {
            BackgroundMode=Environment.BGMode.Sky, Sky=new Sky { SkyMaterial=new ProceduralSkyMaterial() },
            AmbientLightSource=Environment.AmbientSource.Color,AmbientLightEnergy=.62f,FogEnabled=true,FogDensity=.0012f
        };
        parent.AddChild(sky);
        parent.AddChild(sun);
        parent.AddChild(camera);
        camera.Current=true;
        camera.SetCullMaskValue(2,false);
        lens=new(parent,sky,sun,camera,OS.GetCmdlineUserArgs());
        set=new(parent,rail,lens.Classic);
        foreach(var id in film.Timeline.SelectMany(c=>c.Moves).Select(m=>m.Id).Distinct())
            models[id]=new(parent,rail.Roster[id],rail.Assets.GetValueOrDefault(id),lens.Classic);
        for(int i=0;i<wisps.Length;i++)
        {
            var puff=new MeshInstance3D { Mesh=new SphereMesh(),MaterialOverride=new StandardMaterial3D
                { Transparency=BaseMaterial3D.TransparencyEnum.Alpha,AlbedoColor=new Color(.94f,.93f,.87f,.17f) } };
            parent.AddChild(puff);
            wisps[i]=puff;
        }
    }
    public void ToggleLook()
    {
        lens.Set(!lens.Classic);
        set.SetLook(lens.Classic);
        foreach(var model in models.Values) model.SetLook(lens.Classic);
        scene=-1;
    }
    public void Draw(double time)
    {
        var cue=film.At(time);
        var b=lines[cue.Line];
        var s=film.Script.Scenes[cue.Scene];
        var fleet=cue.Moves.Select(m=>Choreography.Sample(rail,cue,m,time)).ToDictionary(v=>v.Id);
        var main=fleet[b.Subject];
        if(scene!=cue.Scene)
        {
            scene=cue.Scene;
            origin=main.Position;
            set.Prepare(origin,origin,gates);
            sky.Environment.FogDensity=s.Weather=="mist"?.004f:.00165f;
            sun.LightColor=new(s.Time=="evening"?"ffbd86":s.Weather=="cloudy"?"edf3ff":"ffe9c6");
        }
        lens.Sample(time);
        float u=(float)Math.Clamp((time-cue.Start)/cue.Duration,0,1);
        int frame=(int)((time-cue.Start-.25)*film.Rate*50);
        float mouth=frame>=0 && frame<cue.Mouth.Length?cue.Mouth[frame]:0;
        foreach(var (id,model) in models)
        {
            var v=fleet.GetValueOrDefault(id);
            bool focus=id==b.Subject;
            float gaze=0;
            if(v!=null && fleet.Count>1)
            {
                var other=focus?fleet.Values.First(x=>x!=v):main;
                Vector3 gap=(other.Position-v.Position).Vec();
                gaze=Mathf.Clamp(gap.Dot(new Vector3(-Mathf.Sin((float)v.Heading),0,Mathf.Cos((float)v.Heading)))*.34f,-.85f,.85f);
                if(Math.Abs(gaze)<.12f) gaze=.33f*Mathf.Cos((float)v.Heading);
            }
            model.Stage(v,origin,time,focus?b.Emotion:"calm",b.Speaker==id?mouth:0,gaze);
        }
        Vector3 p=(main.Position-origin).Vec();
        var forward=new Vector3((float)Math.Cos(main.Heading),0,(float)Math.Sin(main.Heading));
        var side=new Vector3(forward.Z,0,-forward.X)*Mathf.Sign(forward.X);
        var mount=models[main.Id].Mount;
        var face=p+forward*mount.X+Vector3.Up*mount.Y;
        bool title=time<Choreography.Title, end=time>=film.Duration-Choreography.Credits;
        string shot=title || end?"wide":b.Shot;
        float drift=u-.5f;
        var mark=(rail.Route.Nodes.First(n=>n.Id==s.Location).Position-origin).Vec();
        var detail=props.Position(s,cue,b,mark,u);
        if(b.Text.Contains("flopped") || b.Text.Contains("doormat")) shot="cutaway";
        (Vector3 target,Vector3 eye,float fov)=shot switch
        {
            "face"=>(face+Vector3.Down*.08f,face+forward*(4.3f-.38f*u)+side*(1.85f+drift*.5f)+Vector3.Up*.22f,34f),
            "reaction"=>(face,face+forward*5.6f+side*(4.1f-u)+Vector3.Up*.65f,31f),
            "cutaway" when detail is Vector3 prop=>(prop,prop+new Vector3(.58f+drift,.68f,-2.73f),44f),
            "cutaway"=>(p+Vector3.Up*1.24f,p+forward*(2+drift*3)+side*7+Vector3.Up*.73f,35f),
            "low"=>(p+forward*1.55f+Vector3.Up*1.92f,p+forward*(10+drift*3)+side*7.5f+Vector3.Up*1.22f,29f),
            "dolly"=>(p+Vector3.Up*2,p+forward*(6+drift*7)+side*12+Vector3.Up*3.7f,30f),
            _=>(p+forward*2+Vector3.Up*(title?3.8f:2),p+side*21+forward*(15+drift*4)+Vector3.Up*8,32f)
        };
        camera.Fov=fov;
        camera.Position=eye;
        camera.LookAt(target);
        lens.Focus(eye.DistanceTo(target));
        for(int i=0;i<wisps.Length;i++)
        {
            var w=wisps[i];
            w.Visible=rail.Roster[main.Id].WaterCapacity>0;
            float age=((float)time*(main.Speed>0?.77f:.33f)+i/9f)%1;
            float chimney=main.Id switch { "toby"=>2.22f,"thomas"=>3.13f,_=>mount.X-.84f };
            w.Position=p+forward*(chimney-age*age*(float)(main.Speed+1.4))+Vector3.Up*((float)rail.Roster[main.Id].Height+age*3.4f);
            w.Scale=Vector3.One*(.19f+age*(b.Action=="steam"?2.3f:1.14f));
        }
    }
}
