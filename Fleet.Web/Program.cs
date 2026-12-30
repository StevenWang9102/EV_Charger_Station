using Fleet.Web.Components;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseStaticWebAssets();
var fleetApi = builder.Configuration["FleetApi"];
if (string.Equals(fleetApi, "https://ev-charger-api.onrender.com", StringComparison.OrdinalIgnoreCase)
    || string.Equals(fleetApi, "http://ev-charger-api.onrender.com", StringComparison.OrdinalIgnoreCase))
{
    fleetApi = "ev-charger-api:10000";
}
if (string.IsNullOrWhiteSpace(fleetApi))
{
    fleetApi = Environment.GetEnvironmentVariable("RENDER") == "true"
        ? "ev-charger-api:10000"
        : "127.0.0.1:5081";
}
if (!fleetApi.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
    && !fleetApi.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
{
    fleetApi = $"http://{fleetApi}";
}
builder.Services.AddHttpClient<FleetClient>(client =>
{
    client.BaseAddress = new Uri(fleetApi);
    client.Timeout = TimeSpan.FromSeconds(5);
});
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
var app = builder.Build();
app.UseAntiforgery();
app.MapGet("/health", () => Results.Ok());
app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.Run();
