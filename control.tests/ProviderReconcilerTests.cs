using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ZipCloud.Control;

namespace ZipCloud.Control.Tests;

public sealed class ProviderReconcilerTests : IDisposable
{
    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"zipcloud-reconciler-tests-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task MovesAnAllocationWhenItsInstanceIsGone()
    {
        var store = StoreWithAllocation("lost");
        var lost = new FakeProvider("lost", ProviderInstanceState.Lost);
        var working = new FakeProvider("working", ProviderInstanceState.Healthy);
        var reconciler = Reconciler(store, lost, working);

        await reconciler.ReconcileAsync(CancellationToken.None);

        var moved = store.GetAllocation("alloc-test", "tenant-test");
        Assert.NotNull(moved);
        Assert.Equal("working", moved.Provider);
        Assert.Equal("working-alloc-test", moved.ProviderInstanceId);
        Assert.Equal(AllocationStatus.Running, moved.Status);
        Assert.Contains("Failed over from lost", moved.LastError);
        Assert.Equal(1, lost.StopCalls);
        Assert.Equal(0, lost.ProvisionCalls);
        Assert.Equal(1, working.ProvisionCalls);
    }

    [Fact]
    public async Task MovesAllocationsOffAProviderAfterTwoFailedHealthChecks()
    {
        var store = StoreWithAllocation("lost");
        var lost = new FakeProvider("lost", ProviderInstanceState.Unknown, healthy: false);
        var working = new FakeProvider("working", ProviderInstanceState.Healthy);
        var registry = new ProviderRegistry(
            [lost, working],
            NullLogger<ProviderRegistry>.Instance);
        await registry.RefreshHealthAsync(CancellationToken.None);
        await registry.RefreshHealthAsync(CancellationToken.None);
        var reconciler = new ProviderReconciler(
            store,
            registry,
            "tenant-test",
            NullLogger<ProviderReconciler>.Instance);

        await reconciler.ReconcileAsync(CancellationToken.None);

        var moved = store.GetAllocation("alloc-test", "tenant-test");
        Assert.NotNull(moved);
        Assert.Equal("working", moved.Provider);
        Assert.Contains("provider health check failed", moved.LastError);
    }

    [Fact]
    public async Task LeavesAHealthyAllocationInPlace()
    {
        var store = StoreWithAllocation("healthy");
        var healthy = new FakeProvider("healthy", ProviderInstanceState.Healthy);
        var working = new FakeProvider("working", ProviderInstanceState.Healthy);
        var reconciler = Reconciler(store, healthy, working);

        await reconciler.ReconcileAsync(CancellationToken.None);

        var unchanged = store.GetAllocation("alloc-test", "tenant-test");
        Assert.NotNull(unchanged);
        Assert.Equal("healthy", unchanged.Provider);
        Assert.Equal(0, healthy.StopCalls);
        Assert.Equal(0, working.ProvisionCalls);
    }

    [Fact]
    public async Task RecordsAPendingFailoverWhenNoProviderCanTakeOver()
    {
        var store = StoreWithAllocation("lost");
        var lost = new FakeProvider("lost", ProviderInstanceState.Lost);
        var reconciler = Reconciler(store, lost);

        await reconciler.ReconcileAsync(CancellationToken.None);

        var pending = store.GetAllocation("alloc-test", "tenant-test");
        Assert.NotNull(pending);
        Assert.Equal("lost", pending.Provider);
        Assert.Contains("Failover pending", pending.LastError);
    }

    public void Dispose()
    {
        foreach (var suffix in new[] { string.Empty, "-shm", "-wal" })
        {
            File.Delete(_databasePath + suffix);
        }
    }

    private Store StoreWithAllocation(string provider)
    {
        var store = new Store(_databasePath);
        store.Initialize();
        store.InsertAllocation(new Allocation(
            "alloc-test",
            "tenant-test",
            "gpu-rtx4090",
            "test",
            AllocationStatus.Running,
            provider,
            "old-instance",
            "eu-west-1",
            "RTX 4090",
            24,
            "16 vCPU",
            64,
            1024,
            0.69m,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow,
            null,
            null));
        return store;
    }

    private ProviderReconciler Reconciler(Store store, params FakeProvider[] providers) =>
        new(
            store,
            new ProviderRegistry(providers, NullLogger<ProviderRegistry>.Instance),
            "tenant-test",
            NullLogger<ProviderReconciler>.Instance);

    private sealed class FakeProvider(
        string name,
        ProviderInstanceState instanceState,
        bool healthy = true) : IMachineProvider
    {
        public string Name { get; } = name;

        public bool IsConfigured => true;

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
            return Task.FromResult(
                new ProviderProvisionResult($"{Name}-{allocation.Id}", AllocationStatus.Running));
        }

        public Task<ProviderInstanceState> CheckInstanceAsync(
            Allocation allocation,
            CancellationToken cancellationToken) =>
            Task.FromResult(instanceState);

        public Task StopAsync(Allocation allocation, CancellationToken cancellationToken)
        {
            StopCalls++;
            return Task.CompletedTask;
        }
    }
}
