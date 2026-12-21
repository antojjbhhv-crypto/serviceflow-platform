using System.Net;
using ServiceFlow.IntegrationTests.Idempotency;
using ServiceFlow.IntegrationTests.Persistence;

namespace ServiceFlow.IntegrationTests.Contract;

public sealed class HealthReadinessIntegrationTests
{
    [PostgresFact]
    public async Task Ready_endpoint_reports_healthy_with_a_reachable_database()
    {
        await using var harness = await G5HttpHarness.CreateAsync();

        using var ready = await harness.Admin.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        Assert.Equal("Healthy", (await ready.Content.ReadAsStringAsync()).Trim());

        using var live = await harness.Admin.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal("Healthy", (await live.Content.ReadAsStringAsync()).Trim());
    }
}
