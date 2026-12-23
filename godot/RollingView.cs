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
        radius = stock.Wheel > 0 ? (float)stock.Wheel / 2 : .44f;
        Art.Sign(root, stock.Name, new(0, h + .68f, 0), .011f);
        if (asset?.Texture is string file && Image.LoadFromFile(file) is { } image && !image.IsEmpty())
            texture = ImageTexture.CreateFromImage(image);
        if (stock.WaterCapacity > 0)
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
        if (stock.Kind != "road") foreach (int side in new[] { -1, 1 })
        {
            Box(side * (l / 2 - .37f), 1, 0, .21f, .38f, w - .07f, red);
            foreach (int sign in new[] { -1, 1 })
                Cylinder(root, new(side * (l / 2 - .15f), 1, sign * .85f), .19f, .3f, dark, Vector3.Back);
        }
        float[] axles = stock.Id switch
        {
            "percy" => [-1.45f, 1.45f],
            "bertie" => [-2.65f, 2.51f],
            "edward" => [-6.55f, -4.97f, -3.43f, .1f, 2.48f, 5.25f, 6.78f],
            _ => engine ? [-1.93f, 0, 1.93f] : stock.Kind == "coach" ? [-5.9f, -4.2f, 4.2f, 5.9f] : [-1.6f, 1.6f]
        };
        foreach (float x in axles)
        {
            float r = stock.Id == "edward" && (x < 0 || x > 4) ? .49f : radius;
            var axle = new Node3D { Position = new(x, r, 0) };
            root.AddChild(axle);
            wheels.Add(axle);
            foreach (int sign in new[] { -1, 1 })
            {
                float z = stock.Kind == "road" ? 1.11f : .75f;
                Cylinder(axle, new(0, 0, sign * z), r, .15f, "464947", Vector3.Right);
                Cylinder(axle, new(0, 0, sign * (z + .09f)), r * .88f, .05f, engine ? green : dark, Vector3.Right);
                Cylinder(axle, new(0, 0, sign * (z + .15f)), r * .2f, .08f, brass, Vector3.Right);
                Mesh(axle, new BoxMesh { Size = new(r * 1.55f, .08f, .04f) }, new(0, 0, sign * (z + .15f)), "b2ad93");
            }
        }
        if (stock.Id is "bertie" or "toby" or "diesel")
        {
            bool bus = stock.Kind == "road", tram = stock.Id == "toby";
            string body = bus ? "b73e30" : tram ? "a06236" : "38434b";
            float cab = bus || tram ? l - .65f : 2.6f, cx = bus || tram ? 0 : -2.4f;
            Box(0, 1.35f, 0, l - .6f, 1.25f, w, body, true);
            Box(cx, h - 1, 0, cab, 1.75f, w, bus ? cream : body, true);
            Box(cx, h - .1f, 0, cab + .25f, .2f, w + .09f, dark);
            foreach (int sign in new[] { -1, 1 })
            {
                for (float x = -.5f * cab + .63f; x < .5f * cab - .4f; x += 1.12f)
                    Box(cx + x, h - .82f, sign * w * .5f, .92f, 1, .05f, "28424a");
                Box(cx + sign * cab * .5f, h - .82f, 0, .06f, 1, w - .36f, "27434d");
                if (tram)
                {
                    Box(0, .65f, sign * 1.19f, l - .88f, .98f, .1f, "585550");
                    for (int j = -4; j <= 4; j++) Box(sign * (l * .5f - .23f), .54f, j * .27f, .14f, .91f, .11f, dark);
                    for (int j = 0; j < 6; j++) Box(0, 1.18f + j * .19f, sign * w * .5f, l - .63f, .035f, .03f, "633f29");
                }
            }
            if (tram) Cylinder(root, new(2.22f, h, 0), .23f, .61f, dark, Vector3.Up);
            if (!tram && !bus)
            {
                Box(1.33f, 2.11f, 0, 4.8f, 1.54f, w - .4f, body, true);
                for (int i = 0; i < 16; i++) Box(-.55f + i * .25f, 2.26f, 0, .1f, .88f, w - .35f, dark);
                Box(3.78f, 2.08f, 0, .08f, 1.28f, 1.75f, "192427");
            }
        }
        else if (stock.Id is "percy" or "edward")
        {
            bool tender = stock.Id == "edward";
            string paint = tender ? "375786" : "47864f";
            float nose = l / 2 - 1.1f, cab = tender ? -1.08f : -2.32f;
            Cylinder(root, new((cab + nose) / 2, 2.19f, 0), .91f, nose - cab, paint, Vector3.Back);
            Cylinder(root, new(nose, 2.19f, 0), .94f, 1.03f, dark, Vector3.Back);
            Cylinder(root, new(nose - .3f, 3.3f, 0), .3f, 1.03f, dark, Vector3.Up);
            Box(cab, 2.25f, 0, 2.12f, 2.24f, w, paint, true);
            Box(cab, h - .13f, 0, 2.4f, .25f, w + .12f, dark);
            Box(cab, 2.93f, 0, 1.67f, .91f, w + .05f, "294149");
            if (tender)
            {
                Box(-5.14f, 2.1f, 0, 5.36f, 1.86f, w, paint, true);
                Box(-5.14f, 3.03f, 0, 5, .38f, w - .24f, dark);
            }
            else
            {
                Cylinder(root, new(.43f, 2.26f, 0), 1.09f, 3.44f, paint, Vector3.Back);
                Box(.43f, 1.86f, 0, 3.44f, .8f, 2.18f, paint, true);
            }
        }
        else if (engine)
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
        else if (stock.Kind == "tank")
        {
            Cylinder(root, new(0, 2.09f, 0), .96f, l - .85f, "e7e4cd", Vector3.Back);
            Box(0, 3, 0, .9f, .27f, .7f, dark, true);
            foreach (int sign in new[] { -1, 1 }) Cylinder(root, new(sign * 1.7f, 2.09f, 0), 1, .14f, "495d6a", Vector3.Back);
        }
        else if (stock.Kind == "van")
        {
            Box(0, 2, 0, l - .67f, 1.86f, w, "78372b", true);
            Box(0, 3, 0, l - .52f, .24f, w + .11f, dark);
            Box(0, 1.96f, 0, 1.86f, 1.72f, w + .11f, "ab6852");
        }
        else
        {
            string shade = stock.Kind switch { "hopper" => "a1a5a3", "coal" => "424955", _ => "8c6453" };
            Box(0, 1.75f, 0, l - .65f, 1.26f, w, shade, true);
            if (stock.Kind == "hopper") Box(0, 2.22f, 0, l - .45f, .48f, w + .2f, shade);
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
