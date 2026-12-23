using System.Text.Json;
using System.Text.Json.Serialization;
using SodorSim.Core;

namespace SodorSim.Server;

public record Pane(string Target, string Shot);
public record Turn(string Speaker, string Text, string Delivery, [property: JsonRequired] int GapMs);
public record Direction(string Layout, Pane[] Panes, string Rationale, string Tone, string Angle, Turn[] Lines);
public record BrainResult(Direction? Choice, decimal CostUsd, string? Failure = null);
public record Subject(string Id, string? Job, string? Action, string? Destination, string Edge, int X,
    double Mps, int Air180, int Off, int On);
public record Hint(string Id, string Reason, double Heat, double Rank);
public record Situation(string Time, string Layout, Pane[] Live, int ShotSeconds, bool LayoutLocked,
    string? MustShow, Subject[] Cast, Hint[] Hints, string[] Events, string[] Gates,
    string[] RecentExchanges, string[] RecentLayouts, string[] Stats)
{
    public string[] RetiredHooks => BoothMemory.RetiredHooks(RecentExchanges, Cast);
}

public interface INarrator
{
    bool Enabled { get; }
    Task<BrainResult> Decide(Situation scene, CancellationToken token);
}

public sealed partial class Studio
{
    static readonly JsonSerializerOptions Strict = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    static object Schema(Subject[] cast)
    {
        object Options(params string[] values) => new { type = "string", @enum = values };
        var text = new { type = "string" };
        return new
        {
            type = "json_schema",
            json_schema = new
            {
                name = "live_direction", strict = true,
                schema = new
                {
                    type = "object", additionalProperties = false,
                    required = new[] { "layout", "panes", "rationale", "tone", "angle", "lines" },
                    properties = new
                    {
                        layout = Options("single", "pip", "split2", "quad"),
                        panes = new
                        {
                            type = "array", minItems = 1, maxItems = 4,
                            items = new
                            {
                                type = "object", additionalProperties = false, required = new[] { "target", "shot" },
                                properties = new { target = Options(cast.Select(v => v.Id).ToArray()), shot = Options(Director.Shots) }
                            }
                        },
                        rationale = text,
                        tone = text, angle = text,
                        lines = new
                        {
                            type = "array", maxItems = 6,
                            items = new
                            {
                                type = "object", additionalProperties = false,
                                required = new[] { "speaker", "text", "delivery", "gapMs" },
                                properties = new
                                {
                                    speaker = Options("fat_controller", "thin_controller", "narrator"),
                                    text, delivery = text, gapMs = new { type = "integer", minimum = 0, maximum = 400 }
                                }
                            }
                        }
                    }
                }
            }
        };
    }

    static readonly string Guide = string.Join("\n", JsonSerializer.Deserialize<string[]>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "data/broadcast/booth.json")))!);

    public async Task<BrainResult> Decide(Situation scene, CancellationToken token)
    {
        decimal cost = 0;
        try
        {
            string? json = await Complete(Guide, JsonSerializer.Serialize(scene, Protocol.Json), 650,
                token, Schema(scene.Cast), amount => cost = amount);
            if (json == null) return new(null, cost, token.IsCancellationRequested ? "Timeout" :
                cost == 0 && ledger.Read().Spent > Ledger.Limit - Ledger.VoiceReserve - .05m ? "Voice reserve" : "Provider unavailable");
            var direction = JsonSerializer.Deserialize<Direction>(json, Strict);
            if (JsonSerializer.Serialize(direction).Contains(key!, StringComparison.OrdinalIgnoreCase))
                return new(null, cost, "Invalid response");
            return new(direction, cost);
        }
        catch (Exception) { return new(null, cost, "Invalid response"); }
    }
}
