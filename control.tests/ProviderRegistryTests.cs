using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ZipCloud.Control;

namespace ZipCloud.Control.Tests;

public sealed class ProviderRegistryTests
{
    private static readonly Profile GpuProfile = new(
        "gpu-rtx4090",
        "RTX 4090",
        "RTX 4090",
        24,
        "16 vCPU",
        64,
        1024,
        0.69m,
        "eu-west-1");

    private static Allocation Allocation(string provider = "pending") =>
        new(
            "alloc-test",
            "tenant-test",
            GpuProfile.Id,
            "test",
            AllocationStatus.Starting,
            provider,
            null,
            GpuProfile.Region,
            GpuProfile.Gpu,
            GpuProfile.VramGb,
            GpuProfile.Cpu,
            GpuProfile.RamGb,
            GpuProfile.StorageGb,
            GpuProfile.HourlyRate,
            DateTimeOffset.UtcNow,
            null,
            null,
            null);

    [Fact]
    public async Task FailsOverToTheNextProviderWhenProvisioningFails()
    {
        var broken = new FakeProvider("broken", failProvision: true);
        var working = new FakeProvider("working");
        var registry = new ProviderRegistry(
            [broken, working],
            NullLogger<ProviderRegistry>.Instance);

        var result = await registry.ProvisionAsync(GpuProfile, Allocation(), CancellationToken.None);

        Assert.Equal("working", result.Provider);
        Assert.Equal(new[] { "broken", "working" }, result.Attempted);
        Assert.False(registry.Statuses.Single(status => status.Name == "broken").Available);
        Assert.True(registry.Statuses.Single(status => status.Name == "working").Available);
        Assert.Equal(1, working.ProvisionCalls);
    }

    [Fact]
    public async Task SkipsUnconfiguredProviders()
    {
        var unconfigured = new FakeProvider("unconfigured", configured: false);
        var working = new FakeProvider("working");
        var registry = new ProviderRegistry(
            [unconfigured, working],
            NullLogger<ProviderRegistry>.Instance);

        var result = await registry.ProvisionAsync(GpuProfile, Allocation(), CancellationToken.None);

        Assert.Equal("working", result.Provider);
        Assert.Equal(new[] { "working" }, result.Attempted);
        Assert.Equal(0, unconfigured.ProvisionCalls);
    }

    [Fact]
    public async Task ThrowsWhenNoProviderCanProvision()
    {
        var broken = new FakeProvider("broken", failProvision: true);
        var registry = new ProviderRegistry(
            [broken],
            NullLogger<ProviderRegistry>.Instance);

        var error = await Assert.ThrowsAsync<ProviderUnavailableException>(() =>
            registry.ProvisionAsync(GpuProfile, Allocation(), CancellationToken.None));

        Assert.Equal(new[] { "broken" }, error.Attempted);
        Assert.Contains("No configured provider", error.Message);
    }

    [Fact]
    public async Task HealthRefreshMarksAProviderUnavailable()
    {
        var provider = new FakeProvider("flaky", healthy: false);
        var registry = new ProviderRegistry(
            [provider],
            NullLogger<ProviderRegistry>.Instance);

        await registry.RefreshHealthAsync(CancellationToken.None);

        var status = registry.Statuses.Single();
        Assert.False(status.Available);
        Assert.Equal(1, status.ConsecutiveFailures);
        Assert.Equal("health check failed", status.LastError);
    }

    [Fact]
    public async Task StopRoutesToTheAllocationProvider()
    {
        var first = new FakeProvider("first");
        var second = new FakeProvider("second");
        var registry = new ProviderRegistry(
            [first, second],
            NullLogger<ProviderRegistry>.Instance);

        await registry.StopAsync(Allocation("second"), CancellationToken.None);

        Assert.Equal(0, first.StopCalls);
        Assert.Equal(1, second.StopCalls);
    }

    private sealed class FakeProvider(
        string name,
        bool configured = true,
        bool healthy = true,
        bool failProvision = false) : IMachineProvider
    {
        public string Name { get; } = name;

        public bool IsConfigured { get; } = configured;

        public int ProvisionCalls { get; private set; }

        public int StopCalls { get; private set; }

        public Task<bool> CheckHealthAsync(CancellationToken cancellationToken) =>
            Task.FromResult(healthy);

        public Task<ProviderProvisionResult> ProvisionAsync(
            Profile profile,
            Allocation allocation,
            CancellationToken cancellationToken)
        {
            ProvisionCalls++;
            if (failProvision)
            {
                throw new InvalidOperationException("simulated provisioning failure");
            }

            return Task.FromResult(
                new ProviderProvisionResult($"{Name}-{allocation.Id}", AllocationStatus.Running));
        }

        public Task StopAsync(Allocation allocation, CancellationToken cancellationToken)
        {
            StopCalls++;
            return Task.CompletedTask;
        }
    }
}
