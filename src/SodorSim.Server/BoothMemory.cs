using System.Text.RegularExpressions;
using SodorSim.Core;

namespace SodorSim.Server;

public sealed class BoothMemory
{
    readonly Queue<(long Tick, string Story)> stories = new();
    readonly Queue<string> exchanges = new();
    public IEnumerable<string> Recent => exchanges;

    public void Observe(RailEvent e)
    {
        var story = e.Kind switch
        {
            "race" => "Thomas vs Bertie race starts",
            "scheme" => "Diesel schemes",
            "refuel" or "stop" => $"{e.Text.Split(' ')[0]} {e.Kind}s",
            "bump" or "low" or "denial" => e.Text,
            _ => null
        };
        if (story != null) stories.Enqueue((e.Tick, story));
        while (stories.TryPeek(out var item) && (e.Tick - item.Tick) * Simulation.Dt >= 3600) stories.Dequeue();
    }

    public string[] Stats(long tick) => stories.Where(s => (tick - s.Tick) * Simulation.Dt < 3600)
        .GroupBy(s => s.Story).Select(g => $"{g.Key}: {g.Count()}").ToArray();

    public void Remember(Turn[] turns)
    {
        exchanges.Enqueue(string.Join("\n", turns.Select(l => $"{l.Speaker}: {l.Text}")));
        if (exchanges.Count > 10) exchanges.Dequeue();
    }

    static string[] Words(string text) => Regex.Matches(text.ToLowerInvariant(), @"[\p{L}\d]+")
        .Select(m => m.Value).ToArray();

    public static bool Repeats(IEnumerable<string> recent, Turn[] lines)
    {
        HashSet<string> openers = [], phrases = [];
        bool Seen(string text)
        {
            var words = Words(text);
            bool repeat = !openers.Add(string.Join(" ", words.Take(3)));
            for (int i = 0; i + 5 <= words.Length; i++)
                repeat |= !phrases.Add(string.Join(" ", words, i, 5));
            return repeat;
        }
        foreach (var line in recent.SelectMany(e => e.Split('\n'))) Seen(line[(line.IndexOf(':') + 1)..]);
        return lines.Any(l => Seen(l.Text));
    }
}
