using Godot;
using SodorSim.Core;
using Point = SodorSim.Core.Point;

namespace Branchworks;

sealed class StudioView
{
    readonly SubViewport viewport = new() { AudioListenerEnable3D = false, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
    readonly Camera3D camera = new() { Near=.09f, Far=1650, Current=true };
    readonly CameraAttributesPractical focus = new();
    readonly TextureRect surface = new() { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = Control.MouseFilterEnum.Ignore };
    public StudioView(Node3D parent)
    {
        parent.AddChild(viewport);
        viewport.World3D = parent.GetWorld3D();
        viewport.AddChild(camera);
        camera.SetCullMaskValue(2,false);
        surface.Texture = viewport.GetTexture();
        parent.AddChild(surface);
        Hide();
    }
    public void Hide()
    {
        surface.Visible=false;
        viewport.RenderTargetUpdateMode=SubViewport.UpdateMode.Disabled;
    }
    public void Show(Rect2 rect, Point origin, VehicleState vehicle, string shot, ModelLens lens, Camera3D? main)
    {
        surface.Visible=true;
        surface.Position=rect.Position;
        surface.Size=rect.Size;
        viewport.Size=(Vector2I)rect.Size;
        viewport.RenderTargetUpdateMode=SubViewport.UpdateMode.Always;
        var target=(vehicle.Position-origin).Vec()+Vector3.Up*1.85f;
        var nose=new Vector3((float)Math.Cos(vehicle.Heading), (float)vehicle.Grade, (float)Math.Sin(vehicle.Heading));
        var side=new Vector3(-nose.Z,0,nose.X);
        var up=Vector3.Up;
        camera.Fov=lens.Classic ? 36 : 51;
        if (main!=null)
        {
            camera.Transform=main.Transform;
            camera.Fov=main.Fov;
        }
        else
        {
            camera.Position=target+(shot switch
            {
                "Chase" => -nose*18-side*14+up*4,
                "Trackside" => nose*7-side*20+up,
                "Overhead" => nose*22-side*30+up*16,
                "Cab-side" => -nose*4-side*15+up*2,
                "Lineside pan" => nose*13-side*23+up*3,
                _ => nose*15-side*15+up
            });
            camera.LookAt(target,up);
        }
        lens.Focus(camera,focus,(target-camera.Position).Dot(-camera.Basis.Z));
    }
}

partial class Graphics : Control
{
    static readonly Color Ink = new("102e31f3"), Brass = new("ecc078"), Ivory = new("fff6df"), Mint = new("a3d4c7");
    readonly Font face = ThemeDB.FallbackFont;
    readonly SystemFont headline = new() { FontNames=["Georgia","Cambria","serif"], FontWeight=700 };
    public bool Details, Help;
    public Snapshot? Frame;
    public VehicleState[] Subjects = [];
    public string Layout="single", Status="";
    public Commentary? Line;
    public Vector2? Plate;
    public Rect2[] Rectangles => Layout switch
    {
        "pip" => [new(0,0,1600,900),new(1068,99,500,281)],
        "split" => [new(0,0,798,900), new(802,0,798,900)],
        "quad" => [new(0,0,798,448),new(802,0,798,448),new(0,452,798,448),new(802,452,798,448)],
        _ => [new(0,0,1600,900)]
    };
    static Color Chip(string id) => new(id switch
    {
        "percy"=>"7cbe6c", "thomas"=>"4ca8de", "edward"=>"709add", "bertie"=>"e45b40",
        "diesel"=>"818988", "toby"=>"bf8359", _=>"ffe0a5"
    });
    void Box(float x,float y,float w,float h,Color color) => DrawRect(new(x,y,w,h),color);
    void Text(string text,float x,float y,int size,Color color,float width=-1,bool serif=false) =>
        DrawString(serif ? headline : face,new(x,y),text,HorizontalAlignment.Left,width,size,color);
    void Nameplate(VehicleState v,float x,float y)
    {
        float w=face.GetStringSize(v.Name,fontSize:18).X+49;
        Box(x,y,w,33,Ink);
        DrawRect(new Rect2(x,y,w,33),Brass,false,1.5f);
        Box(x+9,y+9,14,15,Chip(v.Id));
        Text(v.Name,x+31,y+23,18,Ivory);
    }
    public override void _Draw()
    {
        if (Frame is not Snapshot s || Subjects.Length==0) return;
        var v=Subjects[0];
        var boxes=Rectangles;
        if (Layout=="pip") DrawRect(boxes[1].Grow(2),Brass,false,4);
        if (Layout is "split" or "quad") Box(798,0,4,900,Ink);
        if (Layout=="quad") Box(0,448,1600,4,Ink);
        for (int i=1;i<Subjects.Length;i++)
        {
            bool upperRight = i==1 && Layout is "split" or "quad";
            Nameplate(Subjects[i],boxes[i].Position.X+(s.Paused && upperRight ? 145 : 18),
                boxes[i].Position.Y+(upperRight ? 99 : 18));
        }
        if (Plate is Vector2 p && Layout is "single" or "pip") Nameplate(v,Math.Clamp(p.X-52,25,Layout=="pip" ? 922 : 1440),Math.Clamp(p.Y-48,s.Paused ? 162 : 106,650));
        else Nameplate(v,27,Layout=="quad" ? 99 : 103);
        Box(26,24,1548,54,Ink);
        Box(26,76,1548,2,Brass);
        DrawCircle(new(49,51),6,s.Paused ? Brass : new Color("ff705f"));
        Text(s.Paused && Status=="LIVE" ? "REMOTE" : Status,65,58,17,Ivory,134);
        float step=1170f/Subjects.Length;
        for (int i=0;i<Subjects.Length;i++)
        {
            var subject=Subjects[i];
            float x=204+step*i;
            Box(x,39,5,23,Chip(subject.Id));
            Text(subject.Name,x+14,59,20,Brass,98,true);
            string action=subject.Duty?.Action switch
            {
                "couple"=>"Loading", "drop" when subject.Speed<.01=>"Unloading", "clear"=>"Clearing",
                "refuel"=>"Service", _ when subject.Speed>.01=>"To", _=>"At"
            };
            string activity=subject.Duty is { } d ? $"{action} · {RailwayLanguage.Place(d.Target)}" : "At rest";
            Text(activity,x+117,58,16,Ivory,step-121);
        }
        Text(TimeSpan.FromSeconds(28800+s.SimTime).ToString(@"hh\:mm\:ss"),1442,59,22,Ivory);
        Box(0,852,1600,48,Ink);
        if (s.Paused)
        {
            Box(679,96,242,55,Ink);
            DrawRect(new Rect2(679,96,242,55),Brass,false,2);
            Box(710,113,6,21,Brass); Box(722,113,6,21,Brass);
            Text("PAUSED",748,133,26,Brass,-1,true);
        }
        string ticker=string.Join("     /     ",s.Events.Reverse().Where(e=>e.Kind is not ("thought" or "conversation")).Take(3).Select(e=>e.Text));
        Text(ticker,184,883,17,Ivory,874);
        Box(1096,873,449,3,Mint);
        foreach (var x in new[]{1096,1179,1250,1352,1454,1545}) DrawCircle(new(x,874),4,Ivory);
        var markers = new List<Vector2>();
        foreach (var u in s.Vehicles.Where(u=>u.Id==u.Consist).OrderBy(u=>u.Position.X))
        {
            float x=1096+Math.Clamp((float)u.Position.X/14100,0,1)*449;
            var pos = new Vector2(x,u.Kind=="road"?885:868);
            while (markers.Any(m=>m.DistanceTo(pos)<15)) pos.X+=15;
            markers.Add(pos);
            DrawCircle(pos,8,Ink);
            DrawCircle(pos,6,Chip(u.Id));
        }
        Text("K",1072,882,15,Brass); Text("F",1559,882,15,Brass);
        if (Line is { } line)
        {
            string who=line.Speaker switch { "fat_controller"=>"The Fat Controller", "thin_controller"=>"The Thin Controller", _=>"The Narrator" };
            var accent=line.Speaker switch { "fat_controller"=>Brass, "thin_controller"=>Mint, _=>new Color("b8d6ff") };
            if (Layout=="quad")
            {
                Box(26,771,1548,71,Ink);
                Box(26,771,252,71,accent);
                Text(who,44,813,20,Ink,227,true);
                bool shortLine=face.GetStringSize(line.Text,fontSize:22).X<1244;
                DrawMultilineString(face,new(299,shortLine?814:798),line.Text,HorizontalAlignment.Left,1244,22,2,Ivory);
            }
            else
            {
                Box(178,733,1244,100,Ink);
                Box(178,733,6,100,accent);
                Box(178,697,277,37,accent);
                Text(who,196,723,22,Ink,255,true);
                DrawMultilineString(face,new(208,774),line.Text,HorizontalAlignment.Left,1194,24,2,Ivory);
            }
        }
        if (Details)
        {
            Box(26,157,353,196,Ink);
            Text($"{v.Name}   /   {v.Speed*2.237:F1} mph",46,191,23,Brass,315,true);
            if (v.Steam is { } plant)
            {
                var center=new Vector2(108,282);
                DrawArc(center,52,Mathf.Pi,Mathf.Tau,40,Mint,6,true);
                DrawLine(center,center+Vector2.Left.Rotated(Mathf.Pi*(float)Math.Clamp(plant.Pressure/1500000,0,1))*46,Brass,4,true);
                Text($"{plant.Pressure/6894.76:F0} psi",73,312,17,Ivory);
                float level=Math.Clamp((float)plant.Water/2400,0,1)*90;
                DrawRect(new Rect2(193,221,21,92),Ivory,false,2);
                Box(195,312-level,17,level,new("74c4e4"));
                Text("Boiler",231,242,16,Mint);
                Text($"{plant.Water:F0} L",231,267,19,Ivory);
                Text($"Tank {plant.Tank:F0} L",231,306,16,Ivory);
            }
            else Text(v.Duty?.Name ?? "Off duty",46,242,21,Ivory);
        }
        if (Help)
        {
            Box(490,220,620,449,Ink);
            Text("Camera guide",534,285,36,Brass,-1,true);
            DrawMultilineString(face,new(534,339),"F1   Free camera & help     /     ?   Help\nF2   Rejoin broadcast         F3   Change look\nTab   Follow vehicle           J   Follow job\nWASD   Fly     Q / E   Height     RMB   Look\nShift / Ctrl   Pace      Wheel   Speed\nH   Instruments      F11   Fullscreen\nEsc   Settings      + / −   Standalone rate\nP   Pause / resume the entire railway",HorizontalAlignment.Left,560,22,-1,Ivory);
        }
    }
}
