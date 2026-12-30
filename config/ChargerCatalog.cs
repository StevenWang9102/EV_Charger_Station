using System.Text.Json;
using System.Text.RegularExpressions;

public sealed record ChargerDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required double Latitude { get; init; }
    public required double Longitude { get; init; }
    public required int Kilowatts { get; init; }
    public required string Simulation { get; init; }
}

public static class ChargerCatalog
{
    public static ChargerDefinition[] Load()
    {
        var configuredPath = Environment.GetEnvironmentVariable("FleetChargerCatalog");
        var path = string.IsNullOrWhiteSpace(configuredPath)
            ? Path.Combine(AppContext.BaseDirectory, "chargers.json")
            : configuredPath;

        try
        {
            using var file = File.OpenRead(path);
            var chargers = JsonSerializer.Deserialize<ChargerDefinition[]>(file, JsonSerializerOptions.Web)
                ?? throw new InvalidDataException("Expected an array of chargers.");
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var charger in chargers)
            {
                if (charger?.Id is not { } id || !Regex.IsMatch(id, @"\A[a-zA-Z0-9_-]+\z") || !ids.Add(id))
                    throw new InvalidDataException("Each charger must have a unique URL-safe ID.");
                if (string.IsNullOrWhiteSpace(charger.Name) ||
                    charger.Latitude is < -90 or > 90 || charger.Longitude is < -180 or > 180 ||
                    charger.Kilowatts <= 0 || charger.Simulation is not ("Ready" or "Faulted" or "Offline"))
                    throw new InvalidDataException($"Invalid settings for charger '{id}'.");
            }

            return chargers;
        }
        catch (Exception error) when (error is IOException or JsonException or InvalidDataException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"Cannot load charger catalog '{path}': {error.Message}", error);
        }
    }
}
