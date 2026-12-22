public record Heartbeat(string Condition);
public record ChargerView(string Id, string Name, double Latitude, double Longitude,
    int Kilowatts, string Status, DateTimeOffset? LastSeen, Guid? Session);
public sealed class Fleet(TimeProvider clock)
{
    private sealed class Device(ChargerView charger)
    {
        public ChargerView Charger { get; set; } = charger;
        public string Condition { get; set; } = "Ready";
    }

    private readonly object gate = new();
    private readonly Dictionary<string, Device> devices = new[]
    {
        new ChargerView("ev-01", "Market Street", 37.784, -122.407, 150, "", null, null),
        new ChargerView("ev-02", "Embarcadero", 37.795, -122.394, 120, "", null, null),
        new ChargerView("ev-03", "Mission District", 37.760, -122.419, 75, "", null, null),
        new ChargerView("ev-04", "Golden Gate Park", 37.769, -122.458, 50, "", null, null)
    }.ToDictionary(charger => charger.Id, charger => new Device(charger));

    public bool Receive(string id, Heartbeat beat)
    {
        lock (gate)
        {
            if (!devices.TryGetValue(id, out var device)) return false;
            device.Condition = beat.Condition;
            device.Charger = device.Charger with { LastSeen = clock.GetUtcNow() };
            return true;
        }
    }

    public ChargerView[] List()
    {
        lock (gate)
        {
            var now = clock.GetUtcNow();
            return devices.Values.Select(device =>
                device.Charger with { Status = StatusAt(device, now) }).ToArray();
        }
    }

    public Guid? Start(string id)
    {
        lock (gate)
        {
            if (!devices.TryGetValue(id, out var device) ||
                StatusAt(device, clock.GetUtcNow()) != "Available") return null;
            var session = Guid.NewGuid();
            device.Charger = device.Charger with { Session = session };
            return session;
        }
    }

    public bool Stop(string id, Guid session)
    {
        lock (gate)
        {
            if (!devices.TryGetValue(id, out var device) || device.Charger.Session != session)
                return false;
            device.Charger = device.Charger with { Session = null };
            return true;
        }
    }

    private static string StatusAt(Device device, DateTimeOffset now)
    {
        if (device.Charger.LastSeen is not { } seen || now - seen >= TimeSpan.FromSeconds(75))
            return "Offline";
        if (device.Condition == "Faulted") return "Faulted";
        return device.Charger.Session.HasValue ? "Charging" : "Available";
    }
}
