using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace FleetApi.Tests;

public sealed class FleetApiContractTests : IDisposable
{
    private const string ChargerId = "ev-01";
    private const string Sessions = "/api/v1/chargers/" + ChargerId + "/sessions";
    private readonly WebApplicationFactory<Fleet> app = new();
    private readonly HttpClient client;

    public FleetApiContractTests() => client = app.CreateClient();

    [Theory]
    [InlineData("ev-01", "Ready", HttpStatusCode.NoContent)]
    [InlineData("ev-01", "ready", HttpStatusCode.BadRequest)]
    [InlineData("ev-01", "Unknown", HttpStatusCode.BadRequest)]
    [InlineData("EV-01", "Ready", HttpStatusCode.NotFound)]
    [InlineData("missing", "Unknown", HttpStatusCode.BadRequest)]
    public async Task HeartbeatValidatesItsConditionAndDeviceId(
        string chargerId, string condition, HttpStatusCode expected)
    {
        using var response = await client.PostAsJsonAsync($"/device/v1/{chargerId}/heartbeat", new { condition });
        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task SessionLifecycleAndRejectedRequestsMatchTheV1Contract()
    {
        using var offlineStart = await client.PostAsync(Sessions, null);
        Assert.Equal(HttpStatusCode.Conflict, offlineStart.StatusCode);
        await ReportReadyAsync();

        using var started = await client.PostAsync(Sessions, null);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        var session = await started.Content.ReadFromJsonAsync<Guid>();
        Assert.NotEqual(Guid.Empty, session);

        using var duplicateStart = await client.PostAsync(Sessions, null);
        Assert.Equal(HttpStatusCode.Conflict, duplicateStart.StatusCode);
        using var wrongSession = await client.DeleteAsync($"{Sessions}/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, wrongSession.StatusCode);
        using var invalidSession = await client.DeleteAsync($"{Sessions}/invalid");
        Assert.Equal(HttpStatusCode.NotFound, invalidSession.StatusCode);

        var charging = await ReadChargerAsync();
        Assert.Equal("Charging", charging.Status);
        Assert.Equal(session, charging.Session);

        using var stopped = await client.DeleteAsync($"{Sessions}/{session}");
        Assert.Equal(HttpStatusCode.NoContent, stopped.StatusCode);
        using var repeatedStop = await client.DeleteAsync($"{Sessions}/{session}");
        Assert.Equal(HttpStatusCode.NotFound, repeatedStop.StatusCode);

        var available = await ReadChargerAsync();
        Assert.Equal("Available", available.Status);
        Assert.Null(available.Session);
    }

    [Fact]
    public async Task ConcurrentStartsCreateExactlyOneSession()
    {
        await ReportReadyAsync();
        var starts = new[] { client.PostAsync(Sessions, null), client.PostAsync(Sessions, null) };
        await Task.WhenAll(starts);
        using var first = await starts[0];
        using var second = await starts[1];

        var successful = Assert.Single(new[] { first, second }, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(new[] { first, second }, response => response.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(await successful.Content.ReadFromJsonAsync<Guid>(), (await ReadChargerAsync()).Session);
    }

    private async Task ReportReadyAsync()
    {
        using var response = await client.PostAsJsonAsync($"/device/v1/{ChargerId}/heartbeat", new { condition = "Ready" });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private async Task<ChargerView> ReadChargerAsync()
    {
        var fleet = Assert.IsType<ChargerView[]>(await client.GetFromJsonAsync<ChargerView[]>("/api/v1/chargers"));
        return Assert.Single(fleet, charger => charger.Id == ChargerId);
    }

    public void Dispose()
    {
        client.Dispose();
        app.Dispose();
    }
}
