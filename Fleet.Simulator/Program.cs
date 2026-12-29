using System.Net.Http.Json;

using var api = new HttpClient { BaseAddress = new Uri(Environment.GetEnvironmentVariable("FleetApi") ?? "http://127.0.0.1:5081"), Timeout = TimeSpan.FromSeconds(5) };
var chargers = ChargerCatalog.Load().Where(charger => charger.Simulation != "Offline").ToArray();
using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));

async Task SendHeartbeat(string id, string condition)
{
    try
    {
        using var response = await api.PostAsJsonAsync($"/device/v1/{id}/heartbeat", new { condition });
        Console.WriteLine($"{DateTimeOffset.Now:T} {id} {(int)response.StatusCode}");
    }
    catch (Exception error) when (error is HttpRequestException or TaskCanceledException)
    {
        Console.Error.WriteLine($"{id}: {error.Message}");
    }
}

do
{
    await Task.WhenAll(chargers.Select(charger => SendHeartbeat(charger.Id, charger.Simulation)));
} while (await timer.WaitForNextTickAsync());
