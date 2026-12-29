using Fleet.Web.Components;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseStaticWebAssets();
builder.Services.AddHttpClient<FleetClient>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["FleetApi"] ?? "http://127.0.0.1:5081");
    client.Timeout = TimeSpan.FromSeconds(5);
});
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
var app = builder.Build();
app.UseAntiforgery();
app.MapGet("/health", () => Results.Ok());
app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.Run();
