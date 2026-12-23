namespace SodorSim.Core;

public readonly record struct Controls(double Regulator, double Cutoff, double Brake, double Firing, bool Inject);

public sealed class SteamPlant(Stock engine, double initialFire = 0.75)
{
    public double Fire { get; private set; } = initialFire;
    public double Pressure { get; private set; } = engine.Pressure * .94;
    public double Water { get; private set; } = 1700;
    public double Tank { get; private set; } = engine.WaterCapacity;
    public double Coal { get; private set; } = engine.CoalCapacity;
    public double Exhaust { get; private set; }
    public double Evaporation { get; private set; }
    public double Vent { get; private set; }
    internal void Refill()
    {
        Tank = engine.WaterCapacity;
        Coal = engine.CoalCapacity;
    }

    public double Effort(double pressure, double regulator, double cutoff) =>
        .85 * pressure * engine.Cylinder * engine.Cylinder * engine.Stroke / engine.Wheel
        * (engine.Cylinders / 2.0) * regulator * Math.Sqrt(cutoff / .75);

    public double Advance(Controls crew, double speed, double dt)
    {
        double feed = Math.Min(Coal / dt, crew.Firing);
        Coal -= feed * dt;
        double burn = Fire * (.12 + .28 * crew.Regulator + .08 * Math.Min(1, speed / 10));
        Fire = Math.Clamp(Fire + (feed - burn) * dt / 95, 0, 1);
        double inject = crew.Inject ? Math.Min(3.5, Tank / dt) : 0;
        Tank -= inject * dt;
        Evaporation = Math.Min(Water / dt, Math.Max(0, burn * 7.1 - .11 - inject * .09));
        Water += (inject - Evaporation) * dt;
        double force = Water < 600 ? 0 : Math.Min(.21 * engine.AdhesiveMass * 9.81, Effort(Pressure, crew.Regulator, crew.Cutoff));
        Exhaust = force * (speed + 1.6) * (3.4 + crew.Cutoff * 2.3) / 1e6;
        // Effective pressure storage includes the heat capacity of the boiler water.
        double next = Pressure + (Evaporation - Exhaust - .12) * dt * 6700;
        Vent = Math.Max(0, next - engine.Pressure) / (dt * 6700);
        Pressure = Math.Clamp(next, 0, engine.Pressure);
        return force;
    }
}

public sealed class Consist(Stock engine, IEnumerable<Stock> coaches)
{
    public List<Stock> Vehicles { get; } = [engine, .. coaches];
    public bool Pushing { get; private set; }
    public double Speed { get; private set; }
    public double Brake { get; private set; }
    public void Uncouple()
    {
        if (Speed != 0) throw new InvalidOperationException("Moving uncoupling");
        Vehicles.RemoveRange(1, Vehicles.Count - 1);
        Pushing = false;
    }
    public void Couple(IEnumerable<Stock> trucks, bool front = true)
    {
        if (Speed != 0 || Vehicles.Count != 1) throw new InvalidOperationException("Unsafe coupling");
        Pushing = front;
        Vehicles.AddRange(trucks);
    }
    public IEnumerable<(Stock vehicle, double offset)> Offsets()
    {
        double end = -engine.Length / 2;
        foreach (var v in Vehicles)
        {
            yield return (v, (Pushing ? 1 : -1) * (end + v.Length / 2));
            end += v.Length;
        }
    }
    public double Advance(Pose track, int direction, Controls crew, SteamPlant? plant, double dt)
    {
        double mass = Vehicles.Sum(v => v.Mass);
        double pull = plant?.Advance(crew, Speed, dt) ??
            crew.Regulator * Math.Min(mass * .85, (engine.Kind == "road" ? 95000 : 250000) / Math.Max(1, Speed));
        Brake += (crew.Brake - Brake) * (1 - Math.Exp(-dt / .55));
        double rolling = mass * (.015 + .00042 * Speed + .000041 * Speed * Speed) + .55 * Speed * Speed;
        double slope = mass * 9.81 * track.Grade * direction;
        double curve = mass * 9.81 * Math.Min(.018, .65 * track.Curvature);
        double old = Speed;
        Speed = Math.Max(0, Speed + dt * ((pull - rolling - slope - curve) / mass - .94 * Brake));
        return (old + Speed) * dt / 2;
    }
    internal void Hold() => Speed = 0;
}
