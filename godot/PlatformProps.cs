using Godot;
using SodorSim.Episodes;

namespace Branchworks;

sealed class PlatformProps
{
    readonly Node3D stand=new(),milk=new(),post=new(),flags=new(),bag=new(),folded=new();
    readonly bool churns,letters;
    static void Shape(Node3D parent,Mesh mesh,Vector3 at,string color)
    {
        parent.AddChild(new MeshInstance3D { Mesh=mesh,Position=at,MaterialOverride=Art.Paint(color) });
    }
    static void Box(Node3D p, Vector3 at, Vector3 size,string color) => Shape(p,new BoxMesh { Size=size },at,color);
    static void Label(Node3D p,string text,Vector3 at,float size)
    {
        p.AddChild(new Label3D { Text=text,Position=at,PixelSize=size,FontSize=44,OutlineSize=4,
            Modulate=new("fff3c8"),OutlineModulate=new("2f2414"),Rotation=new(0,Mathf.Pi,0) });
    }
    public PlatformProps(Node3D parent,Episode film)
    {
        churns=film.Script.Lines().Any(b=>b.Text.Contains("churn",StringComparison.OrdinalIgnoreCase));
        letters=film.Script.Lines().Any(b=>b.Text.Contains("mailbag",StringComparison.OrdinalIgnoreCase));
        parent.AddChild(stand);
        stand.AddChild(milk);stand.AddChild(post);
        milk.AddChild(flags);post.AddChild(bag);post.AddChild(folded);
        Box(stand,new(0,.43f,0),new(4.9f,.13f,.83f),"825035");
        foreach(int sign in new[]{-1,1}) Box(stand,new(sign*2,.22f,0),new(.22f,.45f,.72f),"28493a");
        Box(stand,new(1.67f,.83f,.18f),new(.47f,.66f,.34f),"273d52");
        Shape(stand,new SphereMesh { Radius=.19f,Height=.41f },new(1.67f,1.35f,.18f),"bc865a");
        Box(stand,new(1.67f,1.53f,.17f),new(.46f,.12f,.52f),"1b2f47");
        for(int i=0;i<7;i++)
        {
            float x=i*.464f-1.89f;
            var metal=Art.Paint(i==0?"f3f0ce":"929c9d");
            metal.Metallic=.51f;
            metal.Roughness=i==0?.18f:.48f;
            milk.AddChild(new MeshInstance3D { Mesh=new CylinderMesh { BottomRadius=.217f,TopRadius=.159f,Height=.63f },
                Position=new(x,.83f,0),MaterialOverride=metal });
            Shape(milk,new CylinderMesh { TopRadius=.203f,BottomRadius=.19f,Height=.062f },new(x,1.17f,0),"dadad1");
            if(i!=0) Box(milk,new(x,.996f,-.201f),new(.115f,.158f,.02f),"fff9de");
            Box(flags,new(x,0,0),new(.29f,.26f,.038f),i%2==0?"b83532":"26659d");
        }
        Box(milk,new(-2.22f,1.27f,.21f),new(.085f,1.61f,.07f),"784825");
        Box(milk,new(-1.52f,1.9f,.19f),new(1.66f,.39f,.06f),"255443");
        Label(milk,"ELSBRIDGE",new(-1.52f,1.9f,.15f),.0049f);
        Box(flags,new(-.5f,.14f,0),new(3.55f,.022f,.025f),"eee7cd");
        Shape(bag,new SphereMesh { Radius=.42f,Height=1.06f },new(0,.5f,0),"a77b48");
        Box(bag,new(0,1.01f,0),new(.29f,.15f,.31f),"653e22");
        Box(bag,new(.21f,.858f,-.283f),new(.39f,.175f,.036f),"b13a24");
        Label(bag,"DRYAW",new(.21f,.858f,-.309f),.0018f);
        Label(bag,"ELSBRIDGE",new(0,.48f,-.427f),.0025f);
        Box(folded,Vector3.Zero,new(.92f,.168f,.47f),"80643c");
        Box(folded,new(0,0,-.241f),new(.119f,.189f,.024f),"fff4dd");
    }
    public Vector3? Position(Scene scene,Cue cue,Beat beat,Vector3 mark,float u)
    {
        stand.Visible=letters || churns;
        post.Visible=letters;
        milk.Visible=churns;
        stand.Position=mark+new Vector3(-9,scene.Location=="Dairy"?.08f:1.01f,4.47f);
        bool falling=beat.Text.Contains("dipped",StringComparison.OrdinalIgnoreCase);
        float sag=falling?u:scene.Beats.Any(b=>b.Text.Contains("puddle")) && !beat.Text.Contains("loop,")?1:0;
        flags.Position=new(0,1.44f-sag*1.22f,-.54f);
        flags.Rotation=new(0,0,.04f*Mathf.Sin(u*9)+sag*.24f);
        bag.Position=new(-.75f,.51f,0);
        float drop=beat.Text.Contains("flopped")?Mathf.SmoothStep(.24f,.61f,u):beat.Text.Contains("doormat")?1:0;
        folded.Position=new(.46f,.62f-drop*.52f,-.7f*drop);
        folded.Rotation=new(0,drop*.31f,0);
        return stand.Visible?stand.Position+new Vector3(-.37f,1,0):null;
    }
}
