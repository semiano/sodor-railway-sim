using Godot;
using SodorSim.Core;
using Point = SodorSim.Core.Point;

namespace Branchworks;

static class Art
{
    public static Vector3 Vec(this Point p) => new((float)p.X, (float)p.Y, (float)p.Z);
    public static Point World(this Vector3 p) => new(p.X, p.Y, p.Z);
    public static StandardMaterial3D Paint(string color) => new() { AlbedoColor = new Color(color), Roughness = .83f };
    public static Label3D Sign(Node3D parent, string text, Vector3 at, float scale)
    {
        var label = new Label3D
        {
            Text = text,
            Layers = 2,
            AlphaCut = Label3D.AlphaCutMode.Discard,
            Position = at,
            FontSize = 48,
            PixelSize = scale,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Modulate = new Color("fff4d8"),
            OutlineModulate = new Color("162f32"),
            OutlineSize = 12,
            VisibilityRangeEnd = 130
        };
        parent.AddChild(label);
        return label;
    }
}

sealed class Scenery(Node3D parent, Railway rail, bool classic)
{
    const int Size = 1000;
    readonly Dictionary<Vector2I, Node3D> visible = [];
    readonly Dictionary<Vector2I, Task<Tile>> pending = [];
    readonly Dictionary<string, Material> paint = [];
    Vector3 renderOrigin;
    readonly Dictionary<Vector2I, Tile> tiles = [];
    readonly Dictionary<Vector2I, TriangleMesh> terrain = [];
    readonly BoxMesh box = new();
    readonly SphereMesh clump = new() { RadialSegments = 9, Rings = 5 };
    readonly Texture2D grit = Noise();
    static Texture2D Noise()
    {
        byte[] bytes = new byte[256*256*3];
        new Random(1984).NextBytes(bytes);
        using var img = Image.CreateFromData(256, 256, false, Image.Format.Rgb8, bytes);
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }
    static int Finish(string color) => color switch
    {
        "617e4e" => 1,
        "365939" or "496634" or "486942" or "57753c" => 2,
        "857d73" or "958b7f" => 3,
        "827a68" => 4,
        "59473d" or "765238" or "987452" or "614834" => 5,
        "858587" => 6,
        "9c5746" or "a45e44" or "995139" or "8b6550" => 7,
        "498b9d" => 8,
        _ => 0
    };
    public void SetLook(bool on)
    {
        classic = on;
        paint.Clear();
        foreach (var (id, old) in visible.ToArray())
        {
            old.QueueFree();
            var node = Attach(tiles[id], id);
            node.Position = old.Position;
            visible[id] = node;
        }
    }
    public float Trace(Vector3 eye, Vector3 ray)
    {
        float depth = 240;
        foreach (var (id, node) in visible)
        {
            var local = eye - node.Position;
            var hit = terrain[id].IntersectRay(local, ray);
            if (hit.Count != 0) depth = Math.Min(depth, local.DistanceTo(hit["position"].AsVector3()));
            foreach (var bounds in tiles[id].Props)
                if (bounds.IntersectsSegment(local, local + ray*depth))
                    depth = Math.Min(depth, (bounds.GetCenter()-local).Dot(ray));
        }
        return depth;
    }
    readonly Dictionary<Vector2I, List<(Node3D arm, string block)>> semaphores = [];
    readonly Dictionary<Vector2I, List<(Node3D arm, string id)>> gates = [];
    sealed class Tile
    {
        public List<Vector3> Ground = [];
        public List<Aabb> Props = [];
        public Dictionary<string, List<Transform3D>> Boxes = [];
        public Dictionary<string, List<Transform3D>> Dressing = [];
        public List<(Vector3, string)> Signs = [];
        public List<(Vector3, string)> Signals = [];
        public List<(Vector3, string)> Gates = [];
        public void Box(string color, Vector3 pos, Vector3 size, float yaw = 0, float grade = 0, bool extra = false)
        {
            var groups = extra ? Dressing : Boxes;
            if (!groups.TryGetValue(color, out var list)) groups[color] = list = [];
            var basis = new Basis(Vector3.Up, -yaw) * new Basis(Vector3.Back, grade) * Basis.FromScale(size);
            list.Add(new(basis, pos));
            if (size.Y >= 1) Props.Add(new Aabb(pos-size/2, size));
        }
    }
    static Point Corner(Vector2I id) => new(id.X * Size, 0, id.Y * Size);
    public void Prepare(Point centre, Point origin, GateState[] crossings)
    {
        Stream([centre], origin, [], crossings);
        while(pending.Count>0)
        {
            Task.WaitAll(pending.Values.ToArray());
            Stream([centre], origin, [], crossings);
        }
    }
    public void Stream(IEnumerable<Point> cameras, Point origin, string[] granted, GateState[] crossings)
    {
        if (renderOrigin != origin.Vec())
        {
            renderOrigin = origin.Vec();
            foreach (var mat in paint.Values.OfType<ShaderMaterial>()) mat.SetShaderParameter("origin", renderOrigin);
        }
        var centers = cameras.Select(camera => new Vector2I((int)Math.Floor(camera.X / Size), (int)Math.Floor(camera.Z / Size))).Distinct().ToArray();
        bool Near(Vector2I id) => centers.Any(center => Math.Abs(id.X - center.X) <= 1 && Math.Abs(id.Y - center.Y) <= 1);
        foreach (var (id, node) in visible.ToArray())
        {
            if (!Near(id))
            {
                node.QueueFree();
                visible.Remove(id); semaphores.Remove(id); gates.Remove(id);
                tiles.Remove(id); terrain[id].Dispose(); terrain.Remove(id);
            }
            else node.Position = (Corner(id) - origin).Vec();
        }
        int budget = 1;
        foreach (var (id, task) in pending.ToArray())
        {
            if (!task.IsCompleted) continue;
            pending.Remove(id);
            if (!Near(id)) continue;
            var tile = tiles[id] = task.GetAwaiter().GetResult();
            terrain[id] = new TriangleMesh();
            terrain[id].CreateFromFaces(tile.Ground.ToArray());
            var node = Attach(tile, id);
            node.Position = (Corner(id) - origin).Vec();
            visible.Add(id, node);
            if (--budget == 0) break;
        }
        foreach (var group in semaphores.Values)
            foreach (var (arm, block) in group)
                arm.Rotation = new(granted.Contains(block) ? -.7f : 0, 0, 0);
        foreach (var group in gates.Values)
            foreach (var (arm, gate) in group)
                arm.Rotation = new(0, 0, crossings.Single(c => c.Id == gate).Closed ? 0 : 1.5f);
        for (int radius = 0; radius <= 1; radius++)
            foreach (var center in centers)
            for (int x = -radius; x <= radius; x++)
                for (int z = -radius; z <= radius; z++)
                {
                    var id = center + new Vector2I(x, z);
                    if (pending.Count >= 3) return;
                    if (!visible.ContainsKey(id) && !pending.ContainsKey(id)) pending[id] = Task.Run(() => Generate(id));
                }
    }
    Node3D Attach(Tile t, Vector2I id)
    {
        var node = new Node3D();
        parent.AddChild(node);
        Material ColorOf(string hex)
        {
            if (!paint.ContainsKey(hex))
            {
                if (!classic || DisplayServer.GetName() == "headless") return paint[hex] = Art.Paint(hex);
                var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://set.gdshader") };
                mat.SetShaderParameter("paint", new Color(hex));
                mat.SetShaderParameter("grit", grit);
                mat.SetShaderParameter("kind", Finish(hex));
                mat.SetShaderParameter("origin", renderOrigin);
                paint[hex] = mat;
            }
            return paint[hex];
        }
        var ground = new SurfaceTool();
        ground.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var v in t.Ground) ground.AddVertex(v);
        ground.GenerateNormals();
        node.AddChild(new MeshInstance3D { Mesh = ground.Commit(), MaterialOverride = ColorOf("617e4e") });
        ground.Dispose();
        foreach (var (color, boxes) in classic ? t.Boxes.Concat(t.Dressing) : t.Boxes)
        {
            bool leaf = classic && Finish(color) == 2;
            bool stone = classic && Finish(color) == 3;
            int count = leaf ? 3 : 1;
            var mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = leaf || stone ? clump : box,
                InstanceCount = boxes.Count * count
            };
            for (int i = 0; i < boxes.Count; i++)
            {
                var tr = boxes[i];
                mm.SetInstanceTransform(i*count, stone ? tr.ScaledLocal(new(1.53f,1.68f,1.45f)) : tr);
                if (!leaf) continue;
                mm.SetInstanceTransform(i*count+1, tr.TranslatedLocal(new(.31f,.09f,.16f)).ScaledLocal(Vector3.One*.72f));
                mm.SetInstanceTransform(i*count+2, tr.TranslatedLocal(new(-.32f,-.08f,-.14f)).ScaledLocal(Vector3.One*.81f));
            }
            node.AddChild(new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = ColorOf(color) });
        }
        foreach (var (pos, name) in t.Signs) Art.Sign(node, name, pos, .018f);
        gates[id] = [];
        foreach (var (pos, gate) in t.Gates)
        {
            var arm = new Node3D { Position = pos };
            node.AddChild(arm);
            for (int i = 0; i < 8; i++)
                arm.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new(.81f, .2f, .2f) },
                    Position = new(.4f + i * .81f, 0, 0),
                    MaterialOverride = ColorOf(i % 2 == 0 ? "ae3033" : "fff2d7")
                });
            gates[id].Add((arm, gate));
        }
        semaphores[id] = [];
        foreach (var (pos, block) in t.Signals)
        {
            var arm = new Node3D { Position = pos };
            node.AddChild(arm);
            arm.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new(.1f, .29f, 1.45f) },
                Position = new(0, 0, .65f),
                MaterialOverride = ColorOf("bc3828")
            });
            arm.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new(.115f, .3f, .18f) },
                Position = new(0, 0, 1.04f),
                MaterialOverride = ColorOf("f7edd6")
            });
            semaphores[id].Add((arm, block));
        }
        return node;
    }
    Tile Generate(Vector2I id)
    {
        var t = new Tile();
        var corner = Corner(id);
        var nodes = rail.Route.Nodes;
        bool In(Point p) => p.X >= corner.X && p.X < corner.X + Size && p.Z >= corner.Z && p.Z < corner.Z + Size;
        (double y, double z) Profile(double x)
        {
            var main = rail.Paths["main"];
            double lo = 0, hi = main.At.Values.Max();
            for (int i = 0; i < 24; i++)
            {
                var mid = (lo + hi) / 2;
                if (main.Sample(mid).Position.X < x) lo = mid; else hi = mid;
            }
            var p = main.Sample(lo).Position;
            return (p.Y, p.Z);
        }
        Vector3 Land(int x, int z)
        {
            double u = x + corner.X, v = z + corner.Z;
            var (y, track) = Profile(u);
            if (u is > 0 and < 850 && v > 25)
                y *= Math.Max(Math.Clamp((u - 675) / 175, 0, 1), Math.Clamp((48 - v) / 23, 0, 1));
            double hills = Math.Clamp((Math.Abs(track - v) - 140) / 130, 0, 1) *
                (19 + 12 * Math.Sin(u * .015 + v * .01) + 8 * Math.Cos(v * .037));
            return new(x, (float)(y - .32 + hills), z);
        }
        const int grid = 25;
        for (int x = 0; x < Size; x += grid)
            for (int z = 0; z < Size; z += grid)
            {
                var a = Land(x, z); var b = Land(x + grid, z); var c = Land(x + grid, z + grid); var d = Land(x, z + grid);
                t.Ground.AddRange([a, b, c, a, c, d]);
            }
        var rng = new Random(id.X * 17989 + id.Y * 7793);
        for (int i = 0; i < 550; i++)
        {
            int x = rng.Next(Size), z = rng.Next(Size);
            if (Math.Abs(Profile(x + corner.X).z - z - corner.Z) < 115) continue;
            var p = Land(x, z);
            float h = rng.Next(5, 13);
            t.Box("614834", p + Vector3.Up * (h * .22f), new(.65f, h * .65f, .65f));
            t.Box(i % 2 == 0 ? "365939" : "496634", p + Vector3.Up * (h * .62f), new(h * .54f, h * .52f, h * .55f), i);
            t.Box(i % 2 == 0 ? "486942" : "57753c", p + Vector3.Up * (h * .85f), new(h * .38f, h * .35f, h * .38f), i + .4f);
        }
        // Smaller groves along the main line, clear of the parallel roads and yards.
        for (int i = 0; i < 95; i++)
        {
            int x = rng.Next(Size);
            double u = x + corner.X;
            if (u < 900 || u > 13900) continue;
            int z = (int)(Profile(u).z - corner.Z) + rng.Next(28, 85);
            if (z < 0 || z >= Size) continue;
            var p = Land(x,z);
            float h = rng.Next(4, 11);
            t.Box("614834", p + Vector3.Up * (h*.21f), new(.4f,h*.62f,.4f), extra:true);
            t.Box(i%2 == 0 ? "486942" : "57753c", p + Vector3.Up * (h*.62f), new(h*.59f,h*.78f,h*.54f), i, extra:true);
        }
        foreach (var edge in rail.Edges)
        {
            var start = edge.Sample(0).Position;
            var end = edge.Sample(edge.Length).Position;
            if (end.X < corner.X || start.X >= corner.X + Size) continue;
            for (double s = 0; s < edge.Length; s += .72)
            {
                var pose = edge.Sample(s);
                if (!In(pose.Position)) continue;
                var p = (pose.Position - corner).Vec();
                float a = (float)pose.Yaw, g = (float)pose.Grade;
                var side = new Vector3(-MathF.Sin(a), 0, MathF.Cos(a));
                if (edge.Road)
                {
                    t.Box("696660", p + Vector3.Down * .14f, new(.94f, .22f, 6.2f), a, g);
                    if ((int)s % 8 < 3) t.Box("efdeb9", p + Vector3.Down * .02f, new(.82f, .03f, .12f), a, g);
                    continue;
                }
                t.Box("59473d", p + Vector3.Down * .17f, new(.24f, .13f, 2.55f), a, g);
                float half = (float)rail.Route.Gauge.Metres / 2 + .035f;
                foreach (int sign in new[] { -1, 1 })
                    t.Box("858587", p + side * (half * sign) + Vector3.Down * .06f, new(.75f, .13f, .07f), a, g);
                t.Box("827a68", p + Vector3.Down * .35f, new(.78f, .25f, 3.55f), a, g);
                if (Math.Round(s / .72) % 7 == 0 && edge.Length > 500 && pose.Position.X > 5000)
                {
                    t.Box("765238", p + side * 10 + Vector3.Up * .45f, new(.14f, 1.45f, .14f));
                    t.Box("987452", p + side * 10 + Vector3.Up * .8f, new(5.2f, .14f, .1f), a, g);
                }
            }
        }
        foreach (var crossing in rail.Route.Crossings)
        {
            var at = nodes.Single(n => n.Id == crossing.Id).Position;
            if (!In(at)) continue;
            foreach (int sign in new[] { -1, 1 })
            {
                var pole = (at - corner).Vec() + new Vector3(-3.2f + sign * 9, .7f, sign * 5);
                t.Box("e3d4af", pole, new(.36f, 2, .36f));
                t.Gates.Add((pole + Vector3.Up * .67f, crossing.Id));
            }
        }
        foreach (var site in rail.Route.Industries)
        {
            var at = nodes.Single(n => n.Id == site.Id).Position;
            if (!In(at)) continue;
            var p = (at - corner).Vec();
            void B(string c, float x, float y, float z, float l, float h, float w) =>
                t.Box(c, p + new Vector3(x, y, z), new(l, h, w));
            const string brick = "9c5746", iron = "435354", ochre = "cb8c3d", trim = "f8e6ba";
            t.Signs.Add((p + new Vector3(0, 7, -3), site.Id.ToUpperInvariant()));
            switch (site.Kind)
            {
                case "quarry":
                    for (int j = -7; j <= 7; j++)
                        for (int k = 0; k < 4; k++)
                            B((j + k) % 2 == 0 ? "857d73" : "958b7f", j * 12, k * 5 + 2, 24 + k * 6, 13, 6, 10);
                    foreach (int i in new[] { -1, 1 })
                    {
                        B(iron, 10, 4, i * 2.6f, .55f, 8, .55f);
                        B(iron, 15, 4, i * 2.6f, .55f, 8, .55f);
                    }
                    B(ochre, 12.5f, 6, 0, 6, 2, 6);
                    B(iron, 12.5f, 8, 0, 8, 2, 7);
                    B("a59f96", 12.5f, 9.2f, 0, 7, .6f, 6);
                    break;
                case "quay":
                    B("498b9d", 10, -.19f, 37, 206, .24f, 42);
                    B("98816b", 10, .08f, 13, 190, .6f, 6);
                    for (int i = -6; i <= 6; i++) B(iron, i * 14, .55f, 15, 1, 1, 1);
                    B(iron, 2, 6, 12, 2, 12, 2);
                    B(ochre, 2, 11, 12, 4, 3, 4);
                    B(ochre, 2, 13, 16, 1.1f, 1, 23);
                    B(iron, 2, 9, 26, .1f, 8, .1f);
                    B(iron, 2, 5, 26, .8f, .6f, .8f);
                    for (int i = 0; i < 5; i++) B(i % 2 == 0 ? brick : ochre, 20 + i * 3, 1.8f, 12, 2.8f, 3, 2.8f);
                    break;
                case "shed":
                    float side = site.Id == "JunctionShed" ? -1 : 1;
                    B(brick, 0, 3, 5 * side, 4, 6, 4);
                    B("4a737a", 0, 7, 5 * side, 5.2f, 2.8f, 5.2f);
                    B(iron, 0, 5, 2 * side, .4f, .4f, 5);
                    B("765c48", -8, 1.7f, 5 * side, 8, 3.6f, 5);
                    B("343737", -8, 3.7f, 5 * side, 7, .9f, 4);
                    break;
                case "dairy":
                    B(trim, 0, 3, 14, 23, 6, 12);
                    B(brick, 0, 6, 14, 25, .6f, 13);
                    B("47716a", 0, 2, 7.9f, 4, 4, .2f);
                    for (int j = 0; j < 3; j++) B("cbd3cc", 15 + j * 4, 4, 13, 3.3f, 8, 3.3f);
                    break;
                default:
                    float offset = site.Kind == "exchange" ? -1 : 1;
                    B(brick, 0, 2, 6 * offset, 15, 4, 5);
                    B(iron, 0, 4.2f, 6 * offset, 17, .5f, 6);
                    B(trim, -2, 1.6f, 3.4f * offset, 4, 3.3f, .2f);
                    break;
            }
        }
        foreach (var n in nodes.Where(n => n.Station && In(n.Position)))
        {
            var p = (n.Position - corner).Vec();
            void B(string color, float x, float y, float z, float l, float h, float w) =>
                t.Box(color, p + new Vector3(x, y, z), new(l, h, w));
            B("8b6550", -14, .29f, 4.8f, 60, 1.15f, 6);
            B("cec2a5", -14, .91f, 4.8f, 60, .16f, 6.1f);
            B("fff2ca", -14, 1, 2, 60, .035f, .3f);
            B("a45e44", -14, 3, 8.4f, 19, 4, 5.8f);
            B("344049", -14, 5.05f, 8.4f, 20, .45f, 6.6f);
            B("995139", -20, 5.9f, 9, 1, 2, 1);
            for (int i = -22; i <= -6; i += 4)
            {
                B("f4dca5", i, 2.75f, 5.45f, 1.85f, 2.25f, .2f);
                B("324750", i, 2.75f, 5.3f, 1.6f, 2, .14f);
                B("f4dca5", i, 2.75f, 5.21f, .1f, 2, .1f);
                B("275446", i, 2.48f, 2.8f, .13f, 3, .13f);
            }
            B("295246", -14, 4.02f, 4.1f, 22, .2f, 4);
            B("f8e4b8", -14, 3.88f, 2.1f, 22, .2f, .16f);
            t.Signs.Add((p + new Vector3(9, 3.4f, 3.5f), n.Id.ToUpperInvariant()));
            var exit = rail.Paths["main"].Edges.SingleOrDefault(e => e.From == n.Id);
            B("f4e7d1", 19, 2.35f, 2.9f, .18f, 5.3f, .18f);
            B("252d32", 19, .58f, 2.9f, .24f, 1.66f, .24f);
            B("252d32", 19, 4.85f, 2.9f, .35f, .3f, .35f);
            if (exit != null) t.Signals.Add((p + new Vector3(19, 4.32f, 2.9f), exit.Block));
            for (int i = -40; i < 14; i += 12)
            {
                B("253b35", i, 2.65f, 3.6f, .11f, 3.3f, .11f);
                B("ffdf96", i, 4.38f, 3.6f, .4f, .56f, .4f);
                B("253b35", i, 4.7f, 3.6f, .58f, .12f, .58f);
            }
        }
        return t;
    }
}
