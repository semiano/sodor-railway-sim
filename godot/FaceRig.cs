using Godot;

namespace Branchworks;

// Local X points out of the boiler. The lip contour is a single curved ribbon.
sealed class FaceRig
{
    readonly Node3D plate=new();
    readonly Node3D[] eyes=new Node3D[2], irises=new Node3D[2], brows=new Node3D[2];
    readonly ImmediateMesh lips=new();
    readonly float phase;
    Node3D Bead(Node3D parent,Vector3 at,Vector3 size,string colour)
    {
        var mesh=new MeshInstance3D
        {
            Mesh=new SphereMesh { Radius=1, Height=2, RadialSegments=24, Rings=14 },
            Position=at,Scale=size,MaterialOverride=Art.Paint(colour)
        };
        parent.AddChild(mesh);
        return mesh;
    }
    public FaceRig(Node3D root,Vector3 mount,float radius,string id)
    {
        phase=id.Sum(c=>(int)c)%23*.29f;
        root.AddChild(plate);
        plate.Position=mount;
        plate.Scale=Vector3.One*radius;
        Bead(plate,new(0,0,0),new(.15f,1,1),"343a3d");
        Bead(plate,new(.068f,0,0),new(.19f,.944f,.944f),"bfc1b9");
        for(int i=0;i<2;i++)
        {
            int sign=i*2-1;
            eyes[i]=new() { Position=new(.236f,.154f,.329f*sign) };
            plate.AddChild(eyes[i]);
            Bead(eyes[i],Vector3.Zero,new(.099f,.241f,.211f),"fff9e7");
            irises[i]=new();
            eyes[i].AddChild(irises[i]);
            Bead(irises[i],new(.09f,0,0),new(.042f,.133f,.109f),"304148");
            Bead(irises[i],new(.113f,.005f,0),new(.036f,.099f,.078f),"171c27");
            Bead(irises[i],new(.146f,.054f,-.035f),new(.011f,.032f,.029f),"ffffff");
            brows[i]=Bead(plate,Vector3.Zero,new(.058f,.05f,.204f),"463932");
            Bead(plate,new(.194f,-.214f,.497f*sign),new(.041f,.094f,.13f),"d6a18a");
        }
        Bead(plate,new(.254f,-.104f,0),new(.123f,.104f,.146f),"b1aaa0");
        var paint=Art.Paint("45252a");
        paint.CullMode=BaseMaterial3D.CullModeEnum.Disabled;
        plate.AddChild(new MeshInstance3D { Mesh=lips,MaterialOverride=paint });
        Act(0,"happy",0,0);
    }
    public void Act(double time,string emotion,float mouth,float look)
    {
        float t=(float)time+phase;
        float blink=Mathf.Clamp(Math.Abs(t%3.81f-.4f)*11,.034f,1);
        float slope=emotion switch { "cross"=>.46f,"worried"=>-.38f,"cheeky"=>.23f,_=>.04f };
        float raise=emotion switch { "surprised"=>.13f,"cross"=>-.1f,"sleepy"=>-.07f,_=>0 };
        for(int i=0;i<2;i++)
        {
            int sign=i*2-1;
            eyes[i].Scale=new(1,blink*(emotion=="sleepy"?.52f:1),1);
            irises[i].Position=new(0,.018f*MathF.Sin(1.3f*t),.083f*Mathf.Clamp(look+.25f*MathF.Sin(t*2),-1,1));
            brows[i].Position=new(.209f,.534f+raise+(emotion=="cheeky"?.068f*sign:0)+.014f*MathF.Sin(t*2),.343f*sign);
            brows[i].Rotation=new(-slope*sign,0,0);
        }
        float curve=emotion switch { "cross" or "worried"=>-.118f,"surprised"=>0,"happy" or "cheeky"=>.138f,_=>.065f };
        float open=.029f+.136f*mouth+(emotion=="surprised"?.057f:0);
        lips.ClearSurfaces();
        lips.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        lips.SurfaceSetNormal(Vector3.Right);
        for(int i=0;i<=32;i++)
        {
            float x=(i-16)/16f;
            Vector3 centre=new(.266f-.018f*x*x,-.42f+curve*(x*x-.4f),x*(emotion=="surprised"?.17f:.39f-.075f*mouth));
            var edge=Vector3.Up*(open*MathF.Sqrt(1-x*x));
            lips.SurfaceAddVertex(centre+edge);
            lips.SurfaceAddVertex(centre-edge);
        }
        lips.SurfaceEnd();
    }
}
