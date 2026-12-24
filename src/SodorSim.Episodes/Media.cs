using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace SodorSim.Episodes;

public static class Media
{
    public static decimal TextCost(string model, int input, int output)
    {
        var (read, write) = model switch
        {
            "gpt-6-sol" or "gpt-6.2-sol" => (2m, 10m),
            "gpt-6-luna" => (.1m, .5m),
            "gpt-5.4-mini" => (.75m, 4.5m),
            _ => throw new InvalidOperationException("Unpriced narrator model")
        };
        return (read * input + write * output) / 1_000_000;
    }

    public static async Task<byte[]> Post(HttpClient http, Uri uri, string key, object body, CancellationToken token)
    {
        if (uri.Scheme != "https" && !uri.IsLoopback) throw new InvalidOperationException("HTTPS required");
        using var request = new HttpRequestMessage(HttpMethod.Post, uri) { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new("Bearer", key);
        using var response = await http.SendAsync(request, token);
        response.EnsureSuccessStatusCode();
        var bytes = await response.Content.ReadAsByteArrayAsync(token);
        if (bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(key)) >= 0) throw new InvalidDataException("Rejected response");
        return bytes;
    }

    public static object Speech(string voice, string text, string instructions, string format) =>
        new { model = "gpt-4o-mini-tts", voice, input = text, instructions, response_format = format };

    public static object Completion(string model, string prompt, string scene, int max, object format) => new
    {
        model, reasoning_effort = model == "gpt-6.2-sol" ? "low" : "none", max_completion_tokens = max,
        response_format = format,
        messages = new[] { new { role = "system", content = prompt }, new { role = "user", content = scene } }
    };
}
