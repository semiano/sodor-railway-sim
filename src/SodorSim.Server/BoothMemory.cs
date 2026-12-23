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

    public static bool UnverifiedCount(string text, string[] stats)
    {
        var words = Words(text);
        if (words.Any(w => w is "three" or "four" or "five" or "six" or "seven" or "eight" or "nine"
            or "ten" or "eleven" or "twelve" or "thirteen" or "fourteen" or "fifteen" or "sixteen"
            or "seventeen" or "eighteen" or "nineteen" or "twenty" or "thirty" or "forty" or "fifty"
            or "sixty" or "seventy" or "eighty" or "ninety" or "dozen" or "hundred" or "thousand")) return true;
        foreach (var number in words.Where(w => w.Any(char.IsDigit)))
        {
            if (!stats.Any(stat =>
            {
                var parts = Words(stat);
                return parts[^1] == number && words.Contains(parts[0]) && words.Contains(parts[^2]);
            })) return true;
        }
        return false;
    }

    public static string[] RetiredHooks(IEnumerable<string> recent, Subject[] cast)
    {
        // Don't blacklist live names or locations just because the same job is still in view.
        var live = Words(string.Join(" ", cast.Select(c => $"{c.Id} {c.Job} {c.Destination} {c.Edge}")))
            .ToHashSet();
        return recent.SelectMany(scene => scene.Split('\n').SelectMany(line =>
                Words(line[(line.IndexOf(':') + 1)..])).Distinct())
            .Where(word => word.Length >= 5 && !live.Contains(word))
            .GroupBy(word => word).Where(group => group.Count() >= 2)
            .OrderByDescending(group => group.Count()).Take(15).Select(group => group.Key).ToArray();
    }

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
