using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;
using ZipCloud.Control;

namespace ZipCloud.Control.Tests;

public sealed class ControlApiTests : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly WebApplicationFactory<Program> _factory;
    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"zipcloud-control-tests-{Guid.NewGuid():N}.db");

    public ControlApiTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ZIPCLOUD_DB", _databasePath);
            builder.UseSetting("ZIPCLOUD_PROVIDER", "local");
            builder.UseSetting("ZIPCLOUD_API_KEY", string.Empty);
        });
    }

    [Fact]
    public async Task StartsMultipleAllocationsForTheSameProfile()
    {
        using var client = _factory.CreateClient();

        var first = await StartAsync(client, "gpu-rtx4090", "first");
        var second = await StartAsync(client, "gpu-rtx4090", "second");

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal("gpu-rtx4090", first.ProfileId);
        Assert.Equal("gpu-rtx4090", second.ProfileId);
        Assert.Equal("running", first.Status);

        var allocations = await client.GetFromJsonAsync<List<AllocationDto>>("/machines", JsonOptions);
        Assert.NotNull(allocations);
        Assert.Equal(2, allocations.Count);
    }

    [Fact]
    public async Task StopsAnAllocationAndHidesItFromTheActiveFleet()
    {
        using var client = _factory.CreateClient();
        var allocation = await StartAsync(client, "gpu-rtx4090", "stop-me");

        var withoutId = await client.PostAsync("/machines/stop", null);
        Assert.Equal(HttpStatusCode.BadRequest, withoutId.StatusCode);

        var stopped = await client.PostAsync($"/machines/stop?id={allocation.Id}", null);
        stopped.EnsureSuccessStatusCode();
        var stoppedAllocation = await stopped.Content.ReadFromJsonAsync<AllocationDto>(JsonOptions);
        Assert.NotNull(stoppedAllocation);
        Assert.Equal("stopped", stoppedAllocation.Status);

        var active = await client.GetFromJsonAsync<List<AllocationDto>>("/machines", JsonOptions);
        Assert.NotNull(active);
        Assert.Empty(active);

        var all = await client.GetFromJsonAsync<List<AllocationDto>>("/machines?all=true", JsonOptions);
        Assert.NotNull(all);
        Assert.Single(all);
        Assert.Equal("stopped", all[0].Status);
    }

    [Fact]
    public async Task QueuesAndCancelsAJobAgainstAnAllocation()
    {
        using var client = _factory.CreateClient();
        var allocation = await StartAsync(client, "gpu-rtx4090", "job-host");

        var response = await client.PostAsJsonAsync("/jobs", new
        {
            name = "smoke job",
            kind = "training",
            profileId = allocation.ProfileId,
            allocationId = allocation.Id,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var job = await response.Content.ReadFromJsonAsync<Job>(JsonOptions);
        Assert.NotNull(job);
        Assert.Equal("queued", job.Status);
        Assert.Equal(allocation.Id, job.AllocationId);

        var cancelled = await client.PostAsync($"/jobs/{job.Id}/cancel", null);
        cancelled.EnsureSuccessStatusCode();
        var cancelledJob = await cancelled.Content.ReadFromJsonAsync<Job>(JsonOptions);
        Assert.NotNull(cancelledJob);
        Assert.Equal("cancelled", cancelledJob.Status);
    }

    [Fact]
    public async Task RequiresApiKeyWhenConfigured()
    {
        using var factory = _factory.WithWebHostBuilder(builder =>
            builder.UseSetting("ZIPCLOUD_API_KEY", "test-secret"));
        using var client = factory.CreateClient();

        var health = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);

        var unauthorized = await client.GetAsync("/machines");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);

        client.DefaultRequestHeaders.Add("X-API-Key", "test-secret");
        var authorized = await client.GetAsync("/machines");
        Assert.Equal(HttpStatusCode.OK, authorized.StatusCode);
    }

    public void Dispose()
    {
        foreach (var suffix in new[] { string.Empty, "-shm", "-wal" })
        {
            File.Delete(_databasePath + suffix);
        }
    }

    private static async Task<AllocationDto> StartAsync(HttpClient client, string profileId, string name)
    {
        var response = await client.PostAsync(
            $"/machines/start?profile={Uri.EscapeDataString(profileId)}&name={Uri.EscapeDataString(name)}",
            null);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var allocation = await response.Content.ReadFromJsonAsync<AllocationDto>(JsonOptions);
        Assert.NotNull(allocation);
        return allocation;
    }
}
