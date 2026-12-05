using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ZipCloud.Control;

namespace ZipCloud.Control.Tests;

public sealed class JobExecutorTests : IDisposable
{
    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"zipcloud-job-tests-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task CompletesAQueuedJobOnARunningAllocation()
    {
        var store = CreateStore();
        var allocation = RunningAllocation("alloc-1", "gpu-rtx4090");
        store.InsertAllocation(allocation);
        store.InsertJob(QueuedJob("job-1", "gpu-rtx4090"));
        var runner = new FakeRunner(new AvanTRunResult(true, "{\"schema\":\"avant.execution/v1\"}", 1.25m, null));
        var executor = CreateExecutor(store, runner);

        var ran = await executor.RunOnceAsync(CancellationToken.None);

        Assert.True(ran);
        var job = store.GetJob("job-1", "default");
        Assert.NotNull(job);
        Assert.Equal(JobStatus.Completed, job.Status);
        Assert.Equal(100, job.Progress);
        Assert.Equal("alloc-1", job.AllocationId);
        Assert.Equal(1.25m, job.Cost);
        Assert.NotNull(job.ResultJson);
        Assert.Null(job.LastError);
        Assert.Equal(1, runner.Calls);
    }

    [Fact]
    public async Task LeavesAJobQueuedWhenNoRunningAllocationMatches()
    {
        var store = CreateStore();
        store.InsertJob(QueuedJob("job-2", "gpu-a100-80"));
        var runner = new FakeRunner(new AvanTRunResult(true, "{}", 0m, null));
        var executor = CreateExecutor(store, runner);

        var ran = await executor.RunOnceAsync(CancellationToken.None);

        Assert.False(ran);
        var job = store.GetJob("job-2", "default");
        Assert.NotNull(job);
        Assert.Equal(JobStatus.Queued, job.Status);
        Assert.Equal(0, runner.Calls);
    }

    [Fact]
    public async Task MarksAJobFailedWhenTheRunnerFails()
    {
        var store = CreateStore();
        store.InsertAllocation(RunningAllocation("alloc-2", "gpu-rtx4090"));
        store.InsertJob(QueuedJob("job-3", "gpu-rtx4090"));
        var runner = new FakeRunner(new AvanTRunResult(false, null, 0m, "AvanT binary missing"));
        var executor = CreateExecutor(store, runner);

        var ran = await executor.RunOnceAsync(CancellationToken.None);

        Assert.True(ran);
        var job = store.GetJob("job-3", "default");
        Assert.NotNull(job);
        Assert.Equal(JobStatus.Failed, job.Status);
        Assert.Equal("AvanT binary missing", job.LastError);
        Assert.Null(job.ResultJson);
    }

    [Fact]
    public async Task DoesNotOverwriteACancellationThatArrivesWhileRunning()
    {
        var store = CreateStore();
        store.InsertAllocation(RunningAllocation("alloc-3", "gpu-rtx4090"));
        store.InsertJob(QueuedJob("job-4", "gpu-rtx4090"));
        var runner = new CancellingRunner(store);
        var executor = CreateExecutor(store, runner);

        var ran = await executor.RunOnceAsync(CancellationToken.None);

        Assert.True(ran);
        var job = store.GetJob("job-4", "default");
        Assert.NotNull(job);
        Assert.Equal(JobStatus.Cancelled, job.Status);
        Assert.Null(job.ResultJson);
    }

    [Fact]
    public async Task RequeuesTheJobWhenTheHostShutsDownMidRun()
    {
        var store = CreateStore();
        store.InsertAllocation(RunningAllocation("alloc-5", "gpu-rtx4090"));
        store.InsertJob(QueuedJob("job-5", "gpu-rtx4090"));
        using var cancellation = new CancellationTokenSource();
        var runner = new ShutdownRunner(cancellation);
        var executor = CreateExecutor(store, runner);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => executor.RunOnceAsync(cancellation.Token));

        var job = store.GetJob("job-5", "default");
        Assert.NotNull(job);
        Assert.Equal(JobStatus.Queued, job.Status);
        Assert.Equal(0, job.Progress);
        Assert.Null(job.StartedAt);
        Assert.Null(job.AllocationId);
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

    private static JobExecutor CreateExecutor(Store store, IAvanTRunner runner)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ZIPCLOUD_TENANT_ID"] = "default",
            })
            .Build();
        return new JobExecutor(
            store,
            runner,
            configuration,
            NullLogger<JobExecutor>.Instance);
    }

    private static Allocation RunningAllocation(string id, string profileId) =>
        new(
            id,
            "default",
            profileId,
            id,
            AllocationStatus.Running,
            "local",
            null,
            "eu-west-1",
            "RTX 4090",
            24,
            "16 vCPU",
            64,
            1024,
            2m,
            DateTimeOffset.UtcNow.AddMinutes(-5),
            DateTimeOffset.UtcNow.AddMinutes(-5),
            null,
            null);

    private static Job QueuedJob(string id, string profileId) =>
        new(
            id,
            "default",
            id,
            "training",
            profileId,
            null,
            JobStatus.Queued,
            0,
            DateTimeOffset.UtcNow,
            null,
            null,
            0,
            null);

    private sealed class FakeRunner(AvanTRunResult result) : IAvanTRunner
    {
        public int Calls { get; private set; }

        public Task<AvanTRunResult> RunAsync(
            Job job,
            Allocation allocation,
            CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(result);
        }
    }

    private sealed class ShutdownRunner(CancellationTokenSource cancellation) : IAvanTRunner
    {
        public Task<AvanTRunResult> RunAsync(
            Job job,
            Allocation allocation,
            CancellationToken cancellationToken)
        {
            cancellation.Cancel();
            throw new OperationCanceledException(cancellation.Token);
        }
    }

    private sealed class CancellingRunner(Store store) : IAvanTRunner
    {
        public Task<AvanTRunResult> RunAsync(
            Job job,
            Allocation allocation,
            CancellationToken cancellationToken)
        {
            store.UpdateJob(job with
            {
                Status = JobStatus.Cancelled,
                FinishedAt = DateTimeOffset.UtcNow,
            });
            return Task.FromResult(new AvanTRunResult(
                true,
                "{\"schema\":\"avant.execution/v1\"}",
                1m,
                null));
        }
    }
}
