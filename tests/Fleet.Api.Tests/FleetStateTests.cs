using Xunit;

namespace FleetApi.Tests;

public sealed class FleetStateTests
{
    private const string ChargerId = "ev-01";
    private readonly TestClock clock = new();
    private readonly Fleet fleet;

    public FleetStateTests() => fleet = new Fleet(clock,
        [new ChargerDefinition { Id = ChargerId, Name = "Test charger", Latitude = 0, Longitude = 0,
            Kilowatts = 50, Simulation = "Ready" }]);

    [Fact]
    public void ReadyChargerBecomesOfflineAtTheHeartbeatDeadline()
    {
        Assert.Equal("Offline", Charger.Status);
        Assert.Null(Charger.LastSeen);
        Assert.True(fleet.Receive(ChargerId, new Heartbeat("Ready")));
        Assert.Equal(clock.GetUtcNow(), Charger.LastSeen);

        clock.Advance(TimeSpan.FromMilliseconds(74_999));
        Assert.Equal("Available", Charger.Status);

        clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal("Offline", Charger.Status);
        Assert.Null(fleet.Start(ChargerId));
    }

    [Fact]
    public void SessionSurvivesFaultAndOfflineUntilStopped()
    {
        Assert.True(fleet.Receive(ChargerId, new Heartbeat("Ready")));
        var session = Assert.IsType<Guid>(fleet.Start(ChargerId));
        Assert.True(fleet.Receive(ChargerId, new Heartbeat("Faulted")));
        Assert.Equal("Faulted", Charger.Status);
        Assert.Equal(session, Charger.Session);

        clock.Advance(TimeSpan.FromSeconds(75));
        Assert.Equal("Offline", Charger.Status);
        Assert.Equal(session, Charger.Session);

        Assert.True(fleet.Receive(ChargerId, new Heartbeat("Ready")));
        Assert.Equal("Charging", Charger.Status);
        Assert.Equal(session, Charger.Session);

        clock.Advance(TimeSpan.FromSeconds(75));
        Assert.True(fleet.Stop(ChargerId, session));
        Assert.True(fleet.Receive(ChargerId, new Heartbeat("Ready")));
        Assert.Equal("Available", Charger.Status);
        Assert.Null(Charger.Session);
    }

    private ChargerView Charger => fleet.List().Single(charger => charger.Id == ChargerId);

    private sealed class TestClock : TimeProvider
    {
        private DateTimeOffset now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => now;

        public void Advance(TimeSpan duration) => now += duration;
    }
}
