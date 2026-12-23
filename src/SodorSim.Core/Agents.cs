using System.Net.Http.Json;
using System.Text.Json;

namespace SodorSim.Core;

public sealed class Dispatcher
{
    readonly Dictionary<string, string> locks = new();
    readonly Dictionary<string, string> occupied = new();
    public IReadOnlyDictionary<string, string> Occupied => occupied;
    public int Conflicts { get; private set; }
    public bool Owns(string owner, string block) => locks.GetValueOrDefault(block) == owner;
    public bool Granted(string block) => locks.ContainsKey(block);
    readonly Dictionary<string, string> waiting = [];
    public event Action<string>? Recovery;
    public int CrossingConflicts { get; private set; }
    readonly Dictionary<string,string> gates = [];
    public string? GateOwner(string id) => gates.GetValueOrDefault(id);
    public bool Approach(string id, string owner, double distance)
    {
        if (distance > 220) return true;
        return gates.TryAdd(id, owner) || gates[id] == owner;
    }
    public void CheckGate(string id, string owner, double distance)
    {
        if (distance <= 45 && GateOwner(id) != owner)
        {
            CrossingConflicts++;
            throw new InvalidOperationException($"Unprotected crossing: {id}");
        }
        if (distance > 55 && GateOwner(id) == owner) gates.Remove(id);
    }
    public bool Request(string owner, IEnumerable<string> route)
    {
        var required = route.ToHashSet();
        var blocked = required.FirstOrDefault(b => locks.TryGetValue(b, out var other) && other != owner);
        if (blocked != null)
        {
            waiting[owner] = locks[blocked];
            var cycle = new HashSet<string>();
            string cursor = owner;
            while (cycle.Add(cursor) && waiting.TryGetValue(cursor, out var next)) cursor = next;
            if (cursor == owner)
            {
                // Only stopped requesters participate. Never take an occupied block.
                foreach (var b in locks.Keys.Where(b => cycle.Contains(locks[b]) && !occupied.ContainsKey(b)).ToArray())
                    locks.Remove(b);
                foreach (var id in cycle) waiting.Remove(id);
                Recovery?.Invoke($"Cancelled speculative routes; retry {owner} first");
            }
            return false;
        }
        waiting.Remove(owner);
        foreach (var b in locks.Keys.Where(b => locks[b] == owner && !required.Contains(b) && !occupied.ContainsKey(b)).ToArray())
            locks.Remove(b);
        foreach (var b in required) locks[b] = owner;
        return true;
    }
    public void Report(string owner, IEnumerable<string> footprint)
    {
        var blocks = footprint.ToHashSet();
        if (blocks.Any(b => !Owns(owner, b)))
        {
            Conflicts++;
            throw new InvalidOperationException("Footprint outside movement authority");
        }
        foreach (var b in occupied.Keys.Where(b => occupied[b] == owner).ToArray()) occupied.Remove(b);
        foreach (var b in blocks) occupied[b] = owner;
    }
}

public record Message(string From, string To, string Text);
public sealed class MessageBus
{
    public event Action<Message>? Sent;
    public void Send(Message message) => Sent?.Invoke(message);
}
public interface IConversationProvider
{
    Task<string> Say(Personality profile, string situation, CancellationToken token = default);
}
public sealed class LocalConversation : IConversationProvider
{
    public Task<string> Say(Personality profile, string situation, CancellationToken token = default) =>
        Task.FromResult(profile.Style switch
        {
            "broadcast" => $"{situation}. {profile.Goal}",
            "quick questions" when situation.Contains("late") => $"{situation}. Is that clock racing us again?",
            "quick questions" => $"{situation}. Ready to beat the clock?",
            "short puzzles" => $"{situation}. Did I count every parcel this time?",
            "quiet wit" => $"{situation}. Easy does it on the tramway.",
            "gentle examples" => $"{situation}. I'll help with the heavy ones.",
            "pointed observations" => $"{situation}. My little shortcut might just work.",
            "sporting challenges" => $"{situation}. Last one in waves first!",
            "gentle cautions" => $"{situation}. Give the little ones time to settle, dear.",
            "rearward reports" => $"{situation}. Everyone's snug at the back.",
            "brief" => $"{situation}. Aim: {profile.Goal}.",
            _ => $"{situation}. Let's {profile.Goal}."
        });
}
public sealed class RemoteConversation : IConversationProvider
{
    static readonly HttpClient client = new() { Timeout = TimeSpan.FromSeconds(5) };
    public async Task<string> Say(Personality profile, string situation, CancellationToken token = default)
    {
        string? Env(string key) => Environment.GetEnvironmentVariable("RAIL_CHAT_" + key);
        if (Env("ENABLED") == "1" && Uri.TryCreate(Env("URL"), UriKind.Absolute, out var uri) &&
            (uri.Scheme == "https" || uri.IsLoopback) && Env("MODEL") is string model)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, uri);
                if (Env("KEY") is string key) request.Headers.Authorization = new("Bearer", key);
                request.Content = JsonContent.Create(new
                {
                    model,
                    messages = new[]{new {role="user",
                    content=$"One {profile.Style} railway observation, goal: {profile.Goal}. {situation}"}}
                });
                using var response = await client.SendAsync(request, token);
                response.EnsureSuccessStatusCode();
                using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
                return doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()!;
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException
                or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException)
            { }
        }
        return await new LocalConversation().Say(profile, situation, token);
    }
}
public record Perception(double Remaining, double Speed, double Limit, double Grade, double PressureRatio,
    double Water, double Fire, bool Clear, bool Coupling);

public sealed class EngineAgent
{
    readonly Random random;
    readonly IConversationProvider speech;
    readonly Stock engine;
    public List<string> Memory { get; } = [];
    public List<string> Highlights { get; } = [];
    public string Mood { get; private set; } = "steady";
    volatile string thought = "Awaiting the road";
    public string Thought => thought;
    public string LastMessage { get; private set; } = "";
    public int Index { get; private set; }
    public double Release { get; private set; }
    public int Bid(string kind) => (engine.Personality.Style, kind) switch
    {
        ("short puzzles", "Mail" or "Harbour goods") => 6,
        ("quiet wit", "Stone") => 5,
        ("pointed observations", "Shunt") => 7,
        ("gentle examples", "Goods") => 5,
        ("quick questions", "Passenger") => 8,
        ("sporting challenges", "Bus") => 6,
        _ => 1
    };
    string? recollection;
    internal void Recall(string text)
    {
        Remember(Highlights, text);
        Remember(Memory, text);
        recollection = text;
    }
    public EngineAgent(Stock engine, MessageBus bus, int seed, IConversationProvider? speech = null)
    {
        this.engine = engine;
        random = new(seed);
        this.speech = speech ?? (Environment.GetEnvironmentVariable("RAIL_CHAT_ENABLED") == "1" ?
            new RemoteConversation() : new LocalConversation());
        bus.Sent += m => { if (m.To == engine.Id) Remember(Memory, LastMessage = $"{m.From}: {m.Text}"); };
    }
    static void Remember(List<string> history, string note)
    {
        if (history.Count >= 64) history.RemoveAt(0);
        history.Add(note);
    }
    long generation;
    internal void Restart() => Index = 0;
    public bool Request(Dispatcher dispatcher, IEnumerable<string> route) => dispatcher.Request(engine.Id, route);
    public void Arrive(Step step, double now)
    {
        string note = $"{step.Target}: {step.Action}";
        if (step.Action == "stop" && step.Due > 0 && now > step.Due + 10)
        {
            Mood = engine.Personality.Traits.Contains("fussy") ? "fussy" : "concerned";
            note += $" ({now - step.Due:F0}s late)";
            Remember(Highlights, $"{step.Target} late by {now - step.Due:F0}s");
        }
        if (step.Action != "stop") Remember(Highlights, note);
        Remember(Memory, $"{now:F1}s {engine.Name}: {note}");
        _ = Speak(recollection ?? note + (random.Next(2) == 0 ? " — road checked" : " — crew ready"), Interlocked.Increment(ref generation));
        recollection = null;
        Release = Math.Max(now, step.Due) + step.Dwell;
        Index++;
    }
    async Task Speak(string note, long sequence)
    {
        var line = await speech.Say(engine.Personality, note);
        if (Interlocked.Read(ref generation) == sequence) thought = $"{engine.Name}: {line}";
    }
    public Controls Plan(Perception p)
    {
        double target = Math.Min(p.Limit * (Mood == "fussy" ? .99 : .94), Math.Sqrt(.95 * p.Remaining));
        target = Math.Min(target, .12 + p.Remaining * .45);
        if (p.Coupling && p.Remaining < 6) target = Math.Min(target, .48);
        if (!p.Clear) target = 0;
        double error = target - p.Speed;
        double demand = target == 0 ? 0 : Math.Clamp(error * .68 + .07 + p.Grade * 10, 0, 1);
        double brake = target == 0 ? 1 : Math.Clamp(-error * 1.8, 0, 1);
        double aim = p.PressureRatio < .8 ? .95 : p.Clear ? .72 : .3;
        return new(demand, Math.Clamp(.77 - .032 * p.Speed, .24, .75), brake,
            Math.Clamp(.2 + (aim - p.Fire) * 2, 0, .65), p.Water < 1650);
    }
}
