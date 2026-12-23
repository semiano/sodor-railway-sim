using SodorSim.Core;
using System.Globalization;

double hours = args.Length == 0 ? 1 : double.Parse(args[0], CultureInfo.InvariantCulture);
if (!double.IsFinite(hours) || hours <= 0) return 2;
var sim = new Simulation(new Railway());
Console.WriteLine($"Morning local: {string.Join(", ", sim.Train.Vehicles.Select(v => v.Name))}");
Console.WriteLine($"Stone yard: {string.Join(", ", sim.Data.Schedule.Trucks.Select(id => sim.Data.Roster[id].Name))}");
sim.Bus.Sent += message => Console.WriteLine($"{message.From}: {message.Text}");
double low = sim.Steam.Pressure, high = low;
var schedule = sim.Data.Schedule;
var order = schedule.Steps.Where(s => s.Action == "stop").Select(s => s.Target).ToArray();
long stops = 0, deliveries = 0;
double delivery = sim.Data.Route.Nodes.Single(n => n.Id == schedule.Steps.Single(s => s.Action == "drop").Target).X;
for (long i = 0; i < hours * 3600 / Simulation.Dt; i++)
{
    var action = sim.Current?.Action;
    sim.Tick();
    if (action == "drop" && sim.Current?.Action != action)
    {
        if (sim.Train.Vehicles.Count != 1 || !schedule.Trucks.All(id => sim.Vehicles.Any(v => v.Stock.Id == id && !v.Moving && v.Pose.Position.X > delivery)))
            throw new InvalidOperationException("Delivery failed");
        deliveries++;
    }
    if (sim.StopCount != stops && sim.Stops[^1].Station != order[stops++ % order.Length])
        throw new InvalidOperationException("Stop out of order");
    low = Math.Min(low, sim.Steam.Pressure);
    high = Math.Max(high, sim.Steam.Pressure);
    if (!double.IsFinite(sim.Distance + sim.Train.Speed + sim.Steam.Pressure) || sim.Steam.Water < 600)
        throw new InvalidOperationException($"Invalid state at {sim.Time}");
}
foreach (var stop in sim.Stops)
    Console.WriteLine($"{stop.Station,-12} {stop.Time,7:F1}s  {stop.Time - stop.Due,+6:+0.0;-0.0;0.0}s");
Console.WriteLine($"{sim.Time:F1}s; cycles {sim.Cycles}; stops {stops}; deliveries {deliveries}; pressure {low / 1000:F1}–{high / 1000:F1} kPa; block conflicts {sim.Dispatcher.Conflicts}");
Console.WriteLine($"Shunt: {(sim.Finished ? "complete" : sim.Current!.Action)}; consist: {string.Join(", ", sim.Train.Vehicles.Select(v => v.Name))}");
Console.WriteLine(string.Join("; ", sim.Agent.Highlights));
Console.WriteLine(sim.Agent.Thought);
long expected = (long)(sim.Time / schedule.CycleSeconds);
return sim.Dispatcher.Conflicts != 0 || sim.Cycles < expected || stops < expected * order.Length ||
    deliveries < expected || hours >= 1 && deliveries == 0 ? 1 : 0;
