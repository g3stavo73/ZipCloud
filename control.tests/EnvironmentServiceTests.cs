using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ZipCloud.Control;

namespace ZipCloud.Control.Tests;

public sealed class EnvironmentServiceTests : IDisposable
{
    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"zipcloud-environment-tests-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task CreatesAConfiguredEnvironmentAndPersistsItsPlan()
    {
        var store = CreateStore();
        var service = CreateService(store, new FakeProbe(Plan(true)));

        var environment = await service.CreateAsync("default", Request(), CancellationToken.None);

        Assert.Equal(EnvironmentStatus.Configured, environment.Status);
        Assert.Equal("cpu-matmul", environment.Workload);
        Assert.Equal(128, environment.MatrixSize);
        Assert.NotNull(store.GetEnvironment(environment.Id, "default"));
        Assert.NotNull(store.GetComputePlan(environment.PlanId, "default"));
    }

    [Fact]
    public async Task PersistsARejectedEnvironmentWithoutCallingAvanT()
    {
        var store = CreateStore();
        var probe = new FakeProbe(Plan(true));
        var service = CreateService(store, probe);

        var environment = await service.CreateAsync(
            "default",
            Request() with { Workload = "pytorch-training", Framework = "pytorch" },
            CancellationToken.None);

        Assert.Equal(EnvironmentStatus.Rejected, environment.Status);
        Assert.Contains(environment.Reasons, reason => reason.Contains("not implemented"));
        Assert.Equal(0, probe.Calls);
        Assert.NotNull(store.GetEnvironment(environment.Id, "default"));
    }

    [Fact]
    public async Task RevalidationUpdatesTheDurableDecision()
    {
        var store = CreateStore();
        var probe = new FakeProbe(Plan(true));
        var service = CreateService(store, probe);
        var environment = await service.CreateAsync("default", Request(), CancellationToken.None);
        probe.Plan = Plan(false);

        var updated = await service.ValidateAsync("default", environment.Id, CancellationToken.None);

        Assert.Equal(EnvironmentStatus.Rejected, updated.Status);
        Assert.NotEqual(environment.PlanId, updated.PlanId);
        Assert.NotNull(updated.ValidatedAt);
        Assert.Equal(EnvironmentStatus.Rejected, store.GetEnvironment(environment.Id, "default")?.Status);
    }

    [Fact]
    public async Task QueuesATrainingJobLinkedToAConfiguredEnvironment()
    {
        var store = CreateStore();
        var service = CreateService(store, new FakeProbe(Plan(true)));
        var environment = await service.CreateAsync("default", Request(), CancellationToken.None);

        var job = service.QueueJob("default", environment.Id, new EnvironmentRunRequest("smoke train"));

        Assert.Equal(environment.Id, job.EnvironmentId);
        Assert.Equal("training", job.Kind);
        Assert.Equal(string.Empty, job.ProfileId);
        Assert.Equal(JobStatus.Queued, job.Status);
        Assert.NotNull(store.GetJob(job.Id, "default"));
    }

    [Fact]
    public async Task RejectsJobsOnARejectedEnvironment()
    {
        var store = CreateStore();
        var service = CreateService(store, new FakeProbe(Plan(false)));
        var environment = await service.CreateAsync("default", Request(), CancellationToken.None);

        await Assert.ThrowsAsync<EnvironmentConflictException>(
            () => Task.FromResult(
                service.QueueJob("default", environment.Id, new EnvironmentRunRequest(null))));
    }

    [Fact]
    public async Task DeletionIsBlockedWhileAJobIsActive()
    {
        var store = CreateStore();
        var service = CreateService(store, new FakeProbe(Plan(true)));
        var environment = await service.CreateAsync("default", Request(), CancellationToken.None);
        service.QueueJob("default", environment.Id, new EnvironmentRunRequest(null));

        Assert.Throws<EnvironmentConflictException>(
            () => service.Delete("default", environment.Id));
        Assert.NotNull(store.GetEnvironment(environment.Id, "default"));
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

    private static EnvironmentService CreateService(Store store, IAvanTComputeProbe probe)
    {
        var planner = new ComputePlanner(
            store,
            probe,
            NullLogger<ComputePlanner>.Instance);
        return new EnvironmentService(
            store,
            planner,
            NullLogger<EnvironmentService>.Instance);
    }

    private static EnvironmentRequest Request() =>
        new(
            "cpu training",
            ComputeCatalog.CpuMatmulWorkload,
            ComputeCatalog.NativeCliFramework,
            2,
            512,
            0,
            0,
            0,
            128,
            2);

    private static AvanTPlan Plan(bool feasible) =>
        new(
            "avant.plan/v1",
            feasible,
            [feasible ? "Request fits within measured host CPU and available host RAM." : "Request does not fit."],
            ["No reservation is created."],
            feasible
                ? """{"schema":"avant.plan/v1","feasible":true}"""
                : """{"schema":"avant.plan/v1","feasible":false}""");

    private sealed class FakeProbe(AvanTPlan plan) : IAvanTComputeProbe
    {
        public AvanTPlan Plan { get; set; } = plan;

        public int Calls { get; private set; }

        public Task<AvanTFabric> GetFabricAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<AvanTPlan> PlanAsync(
            AvanTPlanQuery query,
            CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(Plan);
        }
    }
}
