using Xunit;
using ZipCloud.Control;

namespace ZipCloud.Control.Tests;

public sealed class UsageCalculatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CountsOverlappingAllocationIntervalsAcrossDays()
    {
        var allocations = new[]
        {
            Allocation("running", AllocationStatus.Running, Now.AddHours(-2), null, 2m),
            Allocation(
                "overnight",
                AllocationStatus.Stopped,
                new DateTimeOffset(2026, 12, 4, 22, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 12, 5, 2, 0, 0, TimeSpan.Zero),
                1m),
            Allocation(
                "outside-window",
                AllocationStatus.Stopped,
                new DateTimeOffset(2026, 11, 1, 10, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero),
                5m),
        };
        var jobs = new[]
        {
            Job("job-today", Now),
            Job("job-yesterday", new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero)),
        };

        var usage = UsageCalculator.Build(allocations, jobs, Now);

        var today = Assert.Single(usage, day => day.Date == "2026-12-05");
        Assert.Equal(4.0, today.Hours);
        Assert.Equal(6m, today.Cost);
        Assert.Equal(1, today.Jobs);

        var yesterday = Assert.Single(usage, day => day.Date == "2026-12-04");
        Assert.Equal(2.0, yesterday.Hours);
        Assert.Equal(2m, yesterday.Cost);
        Assert.Equal(1, yesterday.Jobs);

        Assert.DoesNotContain(usage, day => day.Date == "2026-11-01");
    }

    [Fact]
    public void DoesNotCountAnAllocationThatNeverStarted()
    {
        var allocations = new[]
        {
            Allocation("failed", AllocationStatus.Failed, null, null, 2m),
        };

        var usage = UsageCalculator.Build(allocations, [], Now);

        Assert.All(usage, day =>
        {
            Assert.Equal(0.0, day.Hours);
            Assert.Equal(0m, day.Cost);
        });
    }

    [Fact]
    public void ReturnsNoRowsForNonPositiveWindow()
    {
        Assert.Empty(UsageCalculator.Build([], [], Now, 0));
    }

    private static Allocation Allocation(
        string id,
        string status,
        DateTimeOffset? startedAt,
        DateTimeOffset? stoppedAt,
        decimal hourlyRate) =>
        new(
            id,
            "default",
            "gpu-rtx4090",
            id,
            status,
            "local",
            null,
            "eu-west-1",
            "RTX 4090",
            24,
            "16 vCPU",
            64,
            1024,
            hourlyRate,
            startedAt ?? Now.AddDays(-2),
            startedAt,
            stoppedAt,
            null);

    private static Job Job(string id, DateTimeOffset queuedAt) =>
        new(
            id,
            "default",
            id,
            "training",
            "gpu-rtx4090",
            null,
            JobStatus.Queued,
            0,
            queuedAt,
            null,
            null,
            0,
            null);
}
