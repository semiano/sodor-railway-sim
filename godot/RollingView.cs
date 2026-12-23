using Godot;
using SodorSim.Core;

namespace Branchworks;

sealed class RollingView
{
    readonly Node3D root = new();
    readonly List<Node3D> wheels = [];
    readonly CpuParticles3D? smoke;
    readonly float radius;
    readonly Stock stock;
    readonly Texture2D? texture;
    double wheelAngle;
    public RollingView(Node3D parent, Stock stock, Asset? asset)
    {
        this.stock = stock;
        parent.AddChild(root);
        float l = (float)stock.Length, w = (float)stock.Width, h = (float)stock.Height;
        bool engine = stock.Kind == "engine";
        radius = engine ? (float)stock.Wheel / 2 : .44f;
        Art.Sign(root, stock.Name, new(0, h + .68f, 0), .011f);
        if (asset?.Texture is string file && Image.LoadFromFile(file) is { } image && !image.IsEmpty())
            texture = ImageTexture.CreateFromImage(image);
        if (engine)
        {
            smoke = new CpuParticles3D
            {
                Amount = 36,
                Lifetime = 2.6,
                Direction = Vector3.Up,
                Spread = 14,
                InitialVelocityMin = 1.1f,
                InitialVelocityMax = 2.3f,
                Gravity = new(-1, 1, 0),
                ScaleAmountMin = .28f,
                ScaleAmountMax = .95f,
                Position = new(l * .32f, h, 0),
                Mesh = new SphereMesh
                {
                    RadialSegments = 8,
                    Rings = 5,
                    Material = new StandardMaterial3D
                    { Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color(.95f, .94f, .87f, .31f) }
                }
            };
            root.AddChild(smoke);
        }
        if (asset?.Model is string model)
        {
            using var gltf = new GltfDocument();
            using var state = new GltfState();
            if (gltf.AppendFromFile(model, state) == Error.Ok && gltf.GenerateScene(state) is Node3D scene)
            {
                root.AddChild(scene);
                return;
            }
        }
        const string dark = "20282b", brass = "d6a451", green = "12665f", cream = "f7dda5", red = "a43f2b";
        void Box(float x, float y, float z, float a, float b, float c, string color, bool skin = false) =>
            Mesh(root, new BoxMesh { Size = new(a, b, c) }, new(x, y, z), color, skin);
        Box(0, 1, 0, l - .55f, .32f, w - .2f, dark);
        foreach (int side in new[] { -1, 1 })
        {
            Box(side * (l / 2 - .37f), 1, 0, .21f, .38f, w - .07f, red);
            foreach (int sign in new[] { -1, 1 })
                Cylinder(root, new(side * (l / 2 - .15f), 1, sign * .85f), .19f, .3f, dark, Vector3.Back);
        }
        float[] axles = engine ? [-1.93f, 0, 1.93f] : stock.Kind == "coach" ? [-5.9f, -4.2f, 4.2f, 5.9f] : [-1.6f, 1.6f];
        foreach (float x in axles)
        {
            var axle = new Node3D { Position = new(x, radius, 0) };
            root.AddChild(axle);
            wheels.Add(axle);
            foreach (int sign in new[] { -1, 1 })
            {
                Cylinder(axle, new(0, 0, sign * .75f), radius, .15f, "464947", Vector3.Right);
                Cylinder(axle, new(0, 0, sign * .84f), radius * .88f, .05f, engine ? green : dark, Vector3.Right);
                Cylinder(axle, new(0, 0, sign * .9f), radius * .2f, .08f, brass, Vector3.Right);
                Mesh(axle, new BoxMesh { Size = new(radius * 1.55f, .08f, .04f) }, new(0, 0, sign * .9f), "b2ad93");
            }
        }
        if (engine)
        {
            Cylinder(root, new(.86f, 2.22f, 0), .93f, 5.8f, green, Vector3.Back);
            Cylinder(root, new(3.53f, 2.22f, 0), .96f, 1.2f, dark, Vector3.Back);
            Cylinder(root, new(4.16f, 2.22f, 0), .78f, .14f, "353d40", Vector3.Back);
            Cylinder(root, new(3.13f, 3.43f, 0), .28f, .87f, dark, Vector3.Up);
            Cylinder(root, new(3.13f, 3.83f, 0), .36f, .12f, brass, Vector3.Up);
            Cylinder(root, new(.45f, 3.17f, 0), .44f, .55f, brass, Vector3.Up);
            Box(-2.95f, 2, 0, 2.68f, 1.72f, w, green, true);
            Box(-2.95f, 3.77f, 0, 2.9f, .24f, w, dark);
            foreach (int sign in new[] { -1, 1 })
            {
                Box(.47f, 1.98f, 1.04f * sign, 4.45f, 1.43f, .56f, green, true);
                Box(.47f, 2.57f, 1.33f * sign, 4.32f, .06f, .04f, brass);
                Box(.47f, 1.49f, 1.33f * sign, 4.32f, .06f, .04f, brass);
                Box(-2.94f, 3.16f, 1.12f * sign, 2.48f, 1, .2f, "263b41");
                foreach (float x in new[] { -4.12f, -2.85f, -1.75f })
                    Box(x, 3.21f, 1.23f * sign, .14f, 1.06f, .2f, green);
                Box(.25f, .54f, sign * 1.02f, 4.68f, .13f, .11f, "ddd4be");
                Box(3, .86f, sign * .97f, 1, .66f, .54f, dark);
            }
        }
        else if (stock.Kind == "coach")
        {
            Box(0, 1.62f, 0, l - .8f, .99f, w, "793831", true);
            Box(0, 2.74f, 0, l - .8f, 1.29f, w, cream, true);
            Box(0, h - .18f, 0, l - .68f, .36f, w, dark);
            foreach (int side in new[] { -1, 1 })
                for (int i = -6; i <= 6; i++)
                    Box(i * 1.06f, 2.76f, side * w / 2, .84f, .94f, .05f, "28424a");
        }
        else
        {
            Box(0, 1.75f, 0, l - .65f, 1.26f, w, "8c6453", true);
            Box(0, 2.38f, 0, l - .89f, .24f, w - .18f, "514f4a");
            for (int i = -2; i <= 2; i++) Box(i, 1.78f, 0, .1f, 1.33f, w + .05f, dark);
        }
    }
    void Mesh(Node3D parent, Mesh mesh, Vector3 center, string color, bool skin = false)
    {
        var material = Art.Paint(color);
        if (skin && texture != null) { material.AlbedoTexture = texture; material.AlbedoColor = Colors.White; }
        parent.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = material, Position = center });
    }
    void Cylinder(Node3D parent, Vector3 center, float r, float length, string color, Vector3 axis)
    {
        Mesh(parent, new CylinderMesh { TopRadius = r, BottomRadius = r, Height = length, RadialSegments = 24 }, center, color);
        if (axis != Vector3.Up) parent.GetChild<Node3D>(-1).Rotate(axis, Mathf.Pi / 2);
    }
    public void Update(VehicleState v, Point origin, double travel)
    {
        root.Position = (v.Position - origin).Vec();
        root.Basis = new Basis(Vector3.Up, -(float)v.Heading) * new Basis(Vector3.Back, (float)v.Grade);
        if (v.Consist != null) wheelAngle -= travel / radius;
        foreach (var axle in wheels) axle.Rotation = Vector3.Back * (float)(wheelAngle % Math.Tau);
        if (smoke != null)
        {
            double exhaust = v.Steam?.ExhaustRate ?? 0;
            smoke.Emitting = exhaust > .001;
            smoke.InitialVelocityMax = 2.3f + (float)exhaust;
            smoke.ScaleAmountMax = .37f + Math.Min(1.1f, (float)exhaust * .42f);
        }
    }
}
