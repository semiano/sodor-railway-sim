using System.Text.Json;

namespace SodorSim.Core;

public record Personality(string Traits, string Style, string Goal, string Provenance);
public record Stock(string Id, string Name, string Prototype, Personality Personality, string Provenance,
    string Confidence, string? Kind, double Length, double Width, double Height, double Mass,
    double Cylinder, double Stroke, double Wheel, double Pressure,
    double AdhesiveMass, int Cylinders, double WaterCapacity, double CoalCapacity,
    string[]? Instances, Dictionary<string, string>? SpecConfidence);
public record Location(string Id, double X, double Y, double Z, bool Station, string Provenance, string Confidence)
{
    public Point Position => new(X, Y, Z);
}
public record Link(string From, string To, double Limit, double[][]? Via, string Provenance, string Confidence, bool Road = false);
public record Gauge(double Metres, string Provenance, string Confidence);
public record Industry(string Id, string Kind, int Capacity, int ProductionSeconds, string Provenance, string Confidence);
public record Crossing(string Id, string Rail, string Road, string Provenance, string Confidence);
public record Route(Location[] Nodes, Link[] Edges, Gauge Gauge, string Provenance, string Confidence,
    Industry[] Industries, Crossing[] Crossings);
public record Step(string Duty, string Path, string Target, int Due, int Dwell, string Action, string Provenance, string Confidence, bool Service = false);
public record District(string Engine, string Path, string[] Stops, string? Shed, string[] Wagons,
    string[] Outbound, string[] Inbound, string Provenance, string Confidence);
public record Schedule(string Engine, string[] Coaches, string[] Trucks, Dictionary<string, string[]> Paths, Step[] Steps,
    int CycleSeconds, District[] Districts);
public record Asset(string? Model, string? Texture, string Provenance);
public record Manifest(Dictionary<string, Asset> Assets);

public sealed class Railway
{
    public Dictionary<string, Stock> Roster { get; }
    public Schedule Schedule { get; }
    public Route Route { get; }
    public Edge[] Edges { get; }
    public Dictionary<string, RailPath> Paths { get; }
    public Dictionary<string, Asset> Assets { get; } = new();
    public Railway(string? root = null, string routeId = "ffarquhar_branch", string timetableId = "timetable", World? world = null)
    {
        root ??= AppContext.BaseDirectory;
        T Read<T>(string file) => JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(root, file)),
            new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? throw new InvalidDataException(file);
        var catalogue = world?.Roster ?? Read<Stock[]>("data/roster.json");
        Roster = catalogue.ToDictionary(s => s.Id);
        foreach (var stock in catalogue)
            foreach (var (id, index) in (stock.Instances ?? []).Select((id, index) => (id, index)))
                Roster.Add(id, stock with { Id = id, Name = $"{stock.Name} #{index + 1}", Instances = null });
        Schedule = world?.Schedule ?? Read<Schedule>($"data/{timetableId}.json");
        Route = world?.Route ?? Read<Route>($"data/routes/{routeId}.json");
        var nodes = Route.Nodes.ToDictionary(n => n.Id);
        Edges = Route.Edges.Select(e => new Edge(e, nodes[e.From].Position, nodes[e.To].Position)).ToArray();
        Paths = Schedule.Paths.ToDictionary(p => p.Key, p => new RailPath(p.Value.Zip(p.Value.Skip(1),
            (a, b) => Edges.Single(e => e.From == a && e.To == b)).ToArray()));
        foreach (var step in Schedule.Steps) _ = Paths[step.Path].At[step.Target];
        const string manifest = "data_packs/manifest.json";
        if (!File.Exists(Path.Combine(root, manifest))) return;
        try
        {
            foreach (var (id, asset) in Read<Manifest>(manifest).Assets ?? [])
            {
                if (!Roster.ContainsKey(id) || asset is null) continue;
                string? Resolve(string? path, params string[] types)
                {
                    if (string.IsNullOrEmpty(path) || path.Contains(':') || Path.IsPathRooted(path)
                        || path.Split('/', '\\').Contains("..") || !types.Contains(Path.GetExtension(path).ToLowerInvariant())) return null;
                    var file = Path.Combine(root, "data_packs", path);
                    return File.Exists(file) ? Path.GetFullPath(file) : null;
                }
                Assets[id] = asset with { Model = Resolve(asset.Model, ".glb"), Texture = Resolve(asset.Texture, ".png") };
            }
        }
        catch (JsonException) { /* Optional art never blocks a service. */ }
    }
}

public readonly record struct Point(double X, double Y, double Z)
{
    public static Point operator +(Point a, Point b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Point operator -(Point a, Point b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Point operator *(Point a, double n) => new(a.X * n, a.Y * n, a.Z * n);
    [System.Text.Json.Serialization.JsonIgnore]
    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
    public static Point Mix(Point a, Point b, double t) => a + (b - a) * t;
}
public readonly record struct Pose(Point Position, double Yaw, double Grade, double Curvature, double Limit);

public sealed class Edge
{
    public bool Road { get; }
    public string From { get; }
    public string To { get; }
    public string Block => From + ":" + To;
    public double Limit { get; }
    public double Length => metres[^1];
    public IReadOnlyList<Point> Geometry => points;
    readonly Point[] points;
    readonly double[] metres, angles;
    public Edge(Link link, Point start, Point end)
    {
        From = link.From; To = link.To; Limit = link.Limit; Road = link.Road;
        var controls = new List<Point> { start };
        foreach (var v in link.Via ?? [])
            controls.Add(new(v[0], start.Y + (end.Y - start.Y) * (v[0] - start.X) / (end.X - start.X), v[1]));
        controls.Add(end);
        var samples = new List<Point> { start };
        for (int i = 1; i < controls.Count - 1; i++)
        {
            var c = controls[i];
            var a = Point.Mix(c, controls[i - 1], .45);
            var b = Point.Mix(c, controls[i + 1], .45);
            for (int j = 0; j <= 40; j++)
            {
                double t = j / 40d;
                samples.Add(Point.Mix(Point.Mix(a, c, t), Point.Mix(c, b, t), t));
            }
        }
        samples.Add(end);
        points = samples.ToArray();
        metres = new double[points.Length];
        angles = new double[points.Length];
        for (int i = 1; i < points.Length; i++)
        {
            var d = points[i] - points[i - 1];
            metres[i] = metres[i - 1] + d.Length;
            angles[i] = Math.Atan2(d.Z, d.X);
        }
        angles[0] = angles[1];
    }
    public Pose Sample(double s)
    {
        int i = Array.BinarySearch(metres, s);
        i = Math.Clamp(i < 0 ? ~i : i, 1, points.Length - 1);
        double ds = metres[i] - metres[i - 1], t = (s - metres[i - 1]) / ds;
        return new(Point.Mix(points[i - 1], points[i], t), angles[i], (points[i].Y - points[i - 1].Y) / ds,
            Math.Abs(angles[i] - angles[i - 1]) / ds, Limit);
    }
}

public sealed class RailPath
{
    public Dictionary<string, double> At { get; } = new();
    public Edge[] Edges { get; }
    public RailPath(Edge[] edges)
    {
        Edges = edges;
        At[edges[0].From] = 0;
        foreach (var e in edges) At[e.To] = At[e.From] + e.Length;
    }
    public (Edge Edge, double Offset) Locate(double s)
    {
        foreach (var e in Edges)
            if (s <= At[e.To]) return (e, s - At[e.From]);
        return (Edges[^1], s - At[Edges[^1].From]);
    }
    public Pose Sample(double s)
    {
        var (edge, offset) = Locate(s);
        return edge.Sample(offset);
    }
    public IEnumerable<Edge> Between(double a, double b) => Edges.Where(e => At[e.From] <= Math.Max(a, b) && At[e.To] >= Math.Min(a, b));
    public IEnumerable<string> Locks(double a, double b) => Between(a, b).SelectMany(e => new[] { e.Block, e.From, e.To });
}
