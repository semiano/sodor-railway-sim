using SodorSim.Server;

if (args is ["--healthcheck"])
{
    using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
    return (await client.GetAsync("http://127.0.0.1:8080/readyz")).IsSuccessStatusCode ? 0 : 1;
}

var ledger = new Ledger(Environment.GetEnvironmentVariable("SODOR_LEDGER") ??
    Path.Combine(AppContext.BaseDirectory, "ledger"), TimeProvider.System);
var clips = new Clips(TimeProvider.System);
if (args is ["--audition", var folder]) return await Studio.Create(ledger, clips).Audition(folder);
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton(ledger);
builder.Services.AddSingleton(clips);
builder.Services.AddSingleton(Studio.Create(ledger, clips));
builder.Services.AddSingleton<IDirectorBrain>(sp => sp.GetRequiredService<Studio>());
builder.Services.AddSingleton<WorldService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<WorldService>());
var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseWebSockets();
app.MapGet("/healthz", () => Results.Text("ok"));
app.MapGet("/readyz", (WorldService world) => world.Ready ? Results.Text("ready") : Results.StatusCode(503));
app.MapGet("/api/world", (WorldService world) => Results.Bytes(world.Map, "application/json"));
app.MapGet("/api/state", (WorldService world) => Results.Bytes(world.Latest.Bytes, "application/json"));
app.MapGet("/metrics", (WorldService world) => Results.Text(world.Metrics + world.BroadcastMetrics));
app.MapGet("/api/broadcast", (WorldService world) => Results.Json(world.Control));
app.MapGet("/api/audio/{id}.mp3", (string id, Clips clips) =>
    clips.Get(id) is byte[] audio ? Results.File(audio, "audio/mpeg") : Results.NotFound());
app.MapGet("/ws", (HttpContext context, WorldService world) => world.Connect(context));

var token = Environment.GetEnvironmentVariable("SODOR_ADMIN_TOKEN");
if (!string.IsNullOrWhiteSpace(token))
{
    app.MapPost("/api/admin", (HttpContext context, WorldService world, Settings settings) =>
    {
        if (context.Request.Headers.Authorization != $"Bearer {token}") return Results.Unauthorized();
        if (settings.TimeScale is <= 0 or > 64) return Results.BadRequest();
        world.Configure(settings);
        return Results.NoContent();
    });
}

app.Run();
return 0;

public partial class Program { }
