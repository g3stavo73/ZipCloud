using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ZipCloud.Control;

namespace ZipCloud.Control.Tests;

public sealed class ComputePlannerTests : IDisposable
{
    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"zipcloud-compute-tests-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task RejectsArtificialAcceleratorUnitsWithoutMappingToCpu()
    {
        var store = CreateStore();
        var probe = new FakeProbe(AvanTPlan(true));
        var planner = CreatePlanner(store, probe);

        var plan = await planner.PlanAsync(
            "default",
            Request(acceleratorUnits: 4),
            CancellationToken.None);

        Assert.Equal(ComputePlanStatus.Rejected, plan.Status);
        Assert.Contains(plan.Reasons, reason => reason.Contains("accelerator", StringComparison.Ordinal));
        Assert.Equal(0, probe.Calls);
        Assert.NotNull(store.GetComputePlan(plan.Id, "default"));
    }

    [Fact]
    public async Task PersistsAFeasibleAvanTPlan()
    {
        var store = CreateStore();
        var probe = new FakeProbe(AvanTPlan(true));
        var planner = CreatePlanner(store, probe);

        var plan = await planner.PlanAsync(
            "default",
            Request(),
            CancellationToken.None);

        Assert.Equal(ComputePlanStatus.Feasible, plan.Status);
        Assert.Equal(1, probe.Calls);
        Assert.Contains("fits", plan.Reasons[0], StringComparison.OrdinalIgnoreCase);
        Assert.False(string.IsNullOrWhiteSpace(plan.PlanJson));
        Assert.NotNull(store.GetComputePlan(plan.Id, "default"));
    }

    [Fact]
    public async Task PersistsAnInfeasibleAvanTPlan()
    {
        var store = CreateStore();
        var probe = new FakeProbe(AvanTPlan(false));
        var planner = CreatePlanner(store, probe);

        var plan = await planner.PlanAsync(
            "default",
            Request(),
            CancellationToken.None);

        Assert.Equal(ComputePlanStatus.Rejected, plan.Status);
        Assert.Contains("does not fit", plan.Reasons[0], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RejectsUnsupportedWorkloadAndFrameworkWithoutCallingAvanT()
    {
        var store = CreateStore();
        var probe = new FakeProbe(AvanTPlan(true));
        var planner = CreatePlanner(store, probe);

        var plan = await planner.PlanAsync(
            "default",
            Request() with { Workload = "pytorch-training", Framework = "pytorch" },
            CancellationToken.None);

        Assert.Equal(ComputePlanStatus.Rejected, plan.Status);
        Assert.Equal(2, plan.Reasons.Count);
        Assert.Equal(0, probe.Calls);
    }

    [Fact]
    public async Task RejectsInvalidRequests()
    {
        var store = CreateStore();
        var planner = CreatePlanner(store, new FakeProbe(AvanTPlan(true)));

        await Assert.ThrowsAsync<ComputeRequestException>(
            () => planner.PlanAsync(
                "default",
                Request() with { CpuCores = 0 },
                CancellationToken.None));
        await Assert.ThrowsAsync<ComputeRequestException>(
            () => planner.PlanAsync(
                "default",
                Request() with { MemoryMb = 0 },
                CancellationToken.None));
    }

    public void Dispose()
    {
        foreach (var suffix in new[] { string.Empty, "-shm", "-wal" })
        {
            File.Delete(_databasePath + suffix);
        }
    }

    private Store CreateStore()
    {
        var store = new Store(_databasePath);
        store.Initialize();
        return store;
    }

    private static ComputePlanner CreatePlanner(Store store, IAvanTComputeProbe probe) =>
        new(store, probe, NullLogger<ComputePlanner>.Instance);

    private static ComputePlanRequest Request(int acceleratorUnits = 0) =>
        new(
            "cpu training plan",
            ComputeCatalog.CpuMatmulWorkload,
            ComputeCatalog.NativeCliFramework,
            2,
            512,
            acceleratorUnits,
            0,
            0);

    private static AvanTPlan AvanTPlan(bool feasible) =>
        new(
            "avant.plan/v1",
            feasible,
            [feasible ? "Request fits within measured host CPU and available host RAM." : "Request does not fit."],
            ["Feasibility is evaluated against a snapshot; no reservation is created."],
            feasible
                ? """{"schema":"avant.plan/v1","feasible":true}"""
                : """{"schema":"avant.plan/v1","feasible":false}""");

    private sealed class FakeProbe(AvanTPlan plan) : IAvanTComputeProbe
    {
        public int Calls { get; private set; }

        public Task<AvanTFabric> GetFabricAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<AvanTPlan> PlanAsync(
            AvanTPlanQuery query,
            CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(plan);
        }
    }
}
