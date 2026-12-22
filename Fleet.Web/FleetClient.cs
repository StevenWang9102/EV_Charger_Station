using System.Net.Http.Json;

public record Charger(string Id, string Name, double Latitude, double Longitude,
    int Kilowatts, string Status, DateTimeOffset? LastSeen, Guid? Session);
public sealed class FleetClient(HttpClient api)
{
    public async Task<Charger[]> List(CancellationToken token) =>
        await api.GetFromJsonAsync<Charger[]>("/api/v1/chargers", token) ?? [];

    public async Task ChangeSession(Charger charger, CancellationToken token)
    {
        var path = $"/api/v1/chargers/{charger.Id}/sessions";
        using var response = charger.Session is { } session
            ? await api.DeleteAsync($"{path}/{session}", token)
            : await api.PostAsync(path, null, token);
        response.EnsureSuccessStatusCode();
    }
}
