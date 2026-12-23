using SodorSim.Core;

double hours = args.Length > 0 ? double.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture) : 6;
var sim = new Simulation(new Railway());
for (long tick = 0; tick < hours * 3600 / Simulation.Dt; tick++) sim.Tick();
foreach (var e in sim.Fleet)
{
    var counts = string.Join(", ", e.Completed.Select(p => $"{p.Key}: {p.Value}"));
    Console.WriteLine($"{e.Stock.Name,-9} max idle {e.MaxIdle:F2}s | {counts}");
    if (e.MaxIdle > 60) Console.WriteLine($"{e.Current} {e.Pose} {e.Steam?.Tank} {e.Steam?.Coal}");
}
Console.WriteLine($"{hours}h | {sim.StopCount} passenger stops | block conflicts {sim.Dispatcher.Conflicts} | crossing conflicts {sim.Dispatcher.CrossingConflicts}");
return sim.Dispatcher.Conflicts + sim.Dispatcher.CrossingConflicts == 0 &&
    sim.Fleet.All(e => e.MaxIdle <= 60 && (hours < 1 || e.Completed.Values.Sum() >= 2)) ? 0 : 1;
