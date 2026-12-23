using SodorSim.Core;
using System.Globalization;

double hours = args.Length == 0 ? 1 : double.Parse(args[0], CultureInfo.InvariantCulture);
if (!double.IsFinite(hours) || hours <= 0) return 2;
var sim = new Simulation(new Railway());
Console.WriteLine($"Morning local: {string.Join(", ", sim.Train.Vehicles.Select(v => v.Name))}");
Console.WriteLine($"Stone yard: {string.Join(", ", sim.Data.Schedule.Trucks.Select(id => sim.Data.Roster[id].Name))}");
sim.Bus.Sent += message => Console.WriteLine($"{message.From}: {message.Text}");
double low = sim.Steam.Pressure, high = low;
for (long i = 0; i < hours * 3600 / Simulation.Dt; i++)
{
    sim.Tick();
    low = Math.Min(low, sim.Steam.Pressure);
    high = Math.Max(high, sim.Steam.Pressure);
    if (!double.IsFinite(sim.Distance + sim.Train.Speed + sim.Steam.Pressure) || sim.Steam.Water < 600)
        throw new InvalidOperationException($"Invalid state at {sim.Time}");
}
foreach (var stop in sim.Stops)
    Console.WriteLine($"{stop.Station,-12} {stop.Time,7:F1}s  {stop.Time - stop.Due,+6:+0.0;-0.0;0.0}s");
Console.WriteLine($"{sim.Time:F1}s; stops {sim.Stops.Count}; pressure {low / 1000:F1}–{high / 1000:F1} kPa; block conflicts {sim.Dispatcher.Conflicts}");
Console.WriteLine($"Shunt: {(sim.Finished ? "complete" : sim.Current!.Action)}; consist: {string.Join(", ", sim.Train.Vehicles.Select(v => v.Name))}");
Console.WriteLine(string.Join("; ", sim.Agent.Highlights));
Console.WriteLine(sim.Agent.Thought);
var order = sim.Data.Route.Nodes.Where(n => n.Station).Select(n => n.Id);
var drop = sim.Data.Schedule.Steps.Single(s => s.Action == "drop");
double delivery = sim.Data.Route.Nodes.Single(n => n.Id == drop.Target).X;
bool delivered = sim.Data.Schedule.Trucks.All(id => sim.Vehicles.Any(v => v.Stock.Id == id && !v.Moving && v.Pose.Position.X > delivery));
return sim.Dispatcher.Conflicts != 0 || !sim.Stops.Select(s => s.Station).SequenceEqual(order.Take(sim.Stops.Count)) ||
    hours >= 1 && (!sim.Finished || sim.Stops.Count != order.Count() || sim.Train.Vehicles.Count != 1 || !delivered) ? 1 : 0;
