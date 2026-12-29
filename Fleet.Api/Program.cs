var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(ChargerCatalog.Load());
builder.Services.AddSingleton<Fleet>();
var app = builder.Build();
app.MapGet("/health", () => Results.Ok());
app.MapPost("/device/v1/{id}/heartbeat", (string id, Heartbeat beat, Fleet fleet) =>
    beat.Condition is "Ready" or "Faulted"
        ? fleet.Receive(id, beat) ? Results.NoContent() : Results.NotFound()
        : Results.BadRequest());
app.MapGet("/api/v1/chargers", (Fleet fleet) => fleet.List());
app.MapPost("/api/v1/chargers/{id}/sessions", (string id, Fleet fleet) =>
    fleet.Start(id) is { } session ? Results.Ok(session) : Results.Conflict());
app.MapDelete("/api/v1/chargers/{id}/sessions/{session:guid}", (string id, Guid session, Fleet fleet) =>
    fleet.Stop(id, session) ? Results.NoContent() : Results.NotFound());
app.Run();
