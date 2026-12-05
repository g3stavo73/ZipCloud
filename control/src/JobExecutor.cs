namespace ZipCloud.Control;

/// <summary>
/// Claims one queued job at a time, runs it through AvanT on a running local
/// allocation, and persists the versioned execution report. It is opt-in via
/// ZIPCLOUD_JOB_EXECUTION so a control plane without AvanT does not fail jobs.
/// </summary>
public sealed class JobExecutor(
    Store store,
    IAvanTRunner runner,
    IConfiguration configuration,
    ILogger<JobExecutor> logger) : BackgroundService
{
    private readonly string _tenantId = configuration["ZIPCLOUD_TENANT_ID"] ?? "default";
    private readonly TimeSpan _pollInterval = TimeSpan.FromSeconds(Math.Max(
        1,
        configuration.GetValue<int?>("ZIPCLOUD_JOB_POLL_SECONDS") ?? 2));

    public async Task<bool> RunOnceAsync(CancellationToken cancellationToken)
    {
        var queued = store.ListJobs(_tenantId)
            .Where(job => job.Status == JobStatus.Queued)
            .OrderBy(job => job.QueuedAt)
            .ToArray();

        foreach (var candidate in queued)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = ResolveTarget(candidate, out var invalidTarget);
            if (invalidTarget is not null)
            {
                store.UpdateJob(candidate with
                {
                    Status = JobStatus.Failed,
                    Progress = 100,
                    FinishedAt = DateTimeOffset.UtcNow,
                    LastError = invalidTarget,
                });
                return true;
            }
            if (target is null)
            {
                continue;
            }

            var now = DateTimeOffset.UtcNow;
            var allocationId = target.Kind == "allocation" ? target.Id : null;
            var job = candidate with
            {
                Status = JobStatus.Running,
                Progress = 5,
                StartedAt = now,
                AllocationId = allocationId,
                FinishedAt = null,
                LastError = null,
            };
            store.UpdateJob(job);

            try
            {
                var result = await runner.RunAsync(job, target, cancellationToken);
                var latest = store.GetJob(job.Id, _tenantId);
                if (latest is null || latest.Status == JobStatus.Cancelled)
                {
                    logger.LogInformation(
                        "Job {JobId} was cancelled while AvanT was running",
                        job.Id);
                    return true;
                }

                store.UpdateJob(job with
                {
                    Status = result.Succeeded ? JobStatus.Completed : JobStatus.Failed,
                    Progress = 100,
                    FinishedAt = DateTimeOffset.UtcNow,
                    Cost = result.Cost,
                    ResultJson = result.ResultJson,
                    LastError = result.Error,
                });
                if (result.Succeeded)
                {
                    logger.LogInformation(
                        "Job {JobId} completed on {TargetKind} {TargetId}",
                        job.Id,
                        target.Kind,
                        target.Id);
                }
                else
                {
                    logger.LogWarning(
                        "Job {JobId} failed on {TargetKind} {TargetId}: {Error}",
                        job.Id,
                        target.Kind,
                        target.Id,
                        result.Error);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                store.UpdateJob(job with
                {
                    Status = JobStatus.Queued,
                    Progress = 0,
                    StartedAt = null,
                    AllocationId = null,
                });
                throw;
            }
            catch (Exception error)
            {
                logger.LogError(error, "Job {JobId} execution crashed", job.Id);
                store.UpdateJob(job with
                {
                    Status = JobStatus.Failed,
                    Progress = 100,
                    FinishedAt = DateTimeOffset.UtcNow,
                    LastError = "job execution crashed",
                });
            }

            return true;
        }

        return false;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception error)
            {
                logger.LogError(error, "Job executor loop failed");
            }

            try
            {
                await Task.Delay(_pollInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private AvanTExecutionTarget? ResolveTarget(Job job, out string? invalidTarget)
    {
        invalidTarget = null;
        if (!string.IsNullOrWhiteSpace(job.EnvironmentId))
        {
            var environment = store.GetEnvironment(job.EnvironmentId, _tenantId);
            if (environment is null)
            {
                invalidTarget = $"environment {job.EnvironmentId} no longer exists";
                return null;
            }
            if (environment.Status != EnvironmentStatus.Configured)
            {
                invalidTarget = $"environment {environment.Id} is {environment.Status}";
                return null;
            }
            return new AvanTExecutionTarget(
                "environment",
                environment.Id,
                environment.Workload,
                environment.CpuCores,
                environment.MemoryMb,
                environment.MatrixSize,
                environment.Threads,
                0m);
        }

        var allocation = ResolveAllocation(job);
        return allocation is null
            ? null
            : new AvanTExecutionTarget(
                "allocation",
                allocation.Id,
                "cpu-matmul",
                0,
                0,
                0,
                0,
                allocation.HourlyRate);
    }

    private Allocation? ResolveAllocation(Job job)
    {
        if (!string.IsNullOrWhiteSpace(job.AllocationId))
        {
            var explicitAllocation = store.GetAllocation(job.AllocationId, _tenantId);
            return explicitAllocation?.Status == AllocationStatus.Running
                ? explicitAllocation
                : null;
        }

        return store.ListAllocations(_tenantId)
            .FirstOrDefault(allocation =>
                allocation.ProfileId == job.ProfileId &&
                allocation.Status == AllocationStatus.Running);
    }
}
