namespace SodorSim.Core;

public record Job(long Id, string Type, string From, string To, int Priority, string[] Wagons,
    string Status = "open", string? Engine = null);
public sealed class Depot(Industry site)
{
    public string Id => site.Id;
    public int Stock { get; private set; } = site.Capacity / 2;
    public int Capacity => site.Capacity;
    public int Delivered { get; private set; }
    internal void Produce(long tick)
    {
        if (tick % (site.ProductionSeconds * 20L) == 0) Stock = Math.Min(Capacity, Stock + 1);
    }
    internal void Load()
    {
        if (Stock == 0) throw new InvalidOperationException($"No stock at {Id}");
        Stock--;
    }
    internal void Receive() => Delivered++;
}

public sealed class JobBoard
{
    readonly Simulation sim;
    readonly List<Job> open = [];
    readonly Queue<Job> done = [];
    readonly Dictionary<string, long> reservations = [];
    readonly Stock controller;
    long serial;
    public Dictionary<string, Depot> Sites { get; }
    public IEnumerable<Job> Jobs => sim.Fleet.Where(e => e.Job != null).Select(e => e.Job!)
        .Concat(open).Concat(done.Reverse());
    public JobBoard(Simulation simulation)
    {
        sim = simulation;
        controller = sim.Data.Roster["sir_topham_hatt"];
        Sites = sim.Data.Route.Industries.ToDictionary(i => i.Id, i => new Depot(i));
        sim.Bus.Sent += m =>
        {
            if (m.To == controller.Id && m is Bid bid)
            {
                var driver = sim.Fleet.Single(e => e.Stock.Id == bid.From);
                var job = open.Single(j => j.Id == bid.Number);
                if (job.Wagons.Any(reservations.ContainsKey)) return;
                foreach (string wagon in job.Wagons) reservations.Add(wagon, job.Id);
                open.Remove(job);
                driver.Assign(job with { Engine = driver.Stock.Id, Status = "assigned" });
                sim.Bus.Send(new(controller.Name, driver.Stock.Id, $"{driver.Stock.Name}: {job.Type} to {job.To}"));
            }
        };
    }
    sealed record Bid(string Driver, long Number, string Offer) : Message(Driver, "sir_topham_hatt", Offer);
    static bool NeedsLoad(string type) => type is not ("Empty" or "Passenger" or "Bus" or "Refuel");
    internal void Post()
    {
        foreach (var site in Sites.Values) site.Produce(sim.Ticks);
        foreach (var e in sim.Fleet)
        {
            var d = e.District;
            // Issue one ticket per available commodity and direction. Old unserved
            // offers retain seniority instead of repeatedly losing to favourite jobs.
            void Offer(string from, string to, string type, int priority)
            {
                if (NeedsLoad(type) && Sites[from].Stock == 0) return;
                if (open.Any(j => j.From == from && j.Type == type)) return;
                open.Add(new(++serial, type, from, to, priority, type == "Refuel" ? [] : d.Wagons));
            }
            foreach (var type in d.Outbound) Offer(d.Stops[0], d.Stops[^1], type, 10);
            foreach (var type in d.Inbound) Offer(d.Stops[^1], d.Stops[0], type, 10);
            if (e.Job != null) continue;
            if (e.NeedsService && d.Shed != null && e.AtServiceEnd)
                Offer(e.Terminal, d.Shed, "Refuel", 100);
            var choice = open.Where(j => j.From == e.Terminal && !j.Wagons.Any(reservations.ContainsKey))
                .OrderByDescending(j => j.Priority + e.Agent.Bid(j.Type) + Math.Min(30, serial - j.Id))
                .ThenBy(j => j.Id).FirstOrDefault();
            if (choice != null) sim.Bus.Send(new Bid(e.Stock.Id, choice.Id, $"Volunteering for {choice.Type}"));
        }
    }
    internal void Load(Job job)
    {
        if (NeedsLoad(job.Type)) Sites[job.From].Load();
    }
    internal void Finish(Working e)
    {
        var job = e.Job!;
        foreach (var wagon in job.Wagons) reservations.Remove(wagon);
        if (NeedsLoad(job.Type)) Sites[job.To].Receive();
        if (done.Count == 16) done.Dequeue();
        done.Enqueue(job with { Status = "done" });
        e.Completed[job.Type] = e.Completed.GetValueOrDefault(job.Type) + 1;
        sim.Log("done", $"{e.Stock.Name} · {job.Type} complete at {job.To}");
    }
}
