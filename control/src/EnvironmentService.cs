namespace ZipCloud.Control;

public sealed class EnvironmentRequestException(string message) : Exception(message);

public sealed class EnvironmentNotFoundException(string message) : Exception(message);

public sealed class EnvironmentConflictException(string message) : Exception(message);

/// <summary>
/// Owns the durable AI environment configuration. Creating or validating an
/// environment runs a real AvanT plan; the environment itself is a
/// configuration record, not a reservation. Jobs linked to a configured
/// environment are executed through AvanT's bounded cpu-matmul runtime.
/// </summary>
public sealed class EnvironmentService(
    Store store,
    ComputePlanner planner,
    ILogger<EnvironmentService> logger)
{
    public async Task<AiEnvironment> CreateAsync(
        string tenantId,
        EnvironmentRequest request,
        CancellationToken cancellationToken)
    {
        var name = NormalizeName(request.Name);
        if (store.GetEnvironmentByName(name, tenantId) is not null)
        {
            throw new EnvironmentConflictException($"environment '{name}' already exists");
        }

        var normalized = Validate(request, name);
        var plan = await planner.PlanAsync(
            tenantId,
            PlanRequest(normalized),
            cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var environment = new AiEnvironment(
            $"env-{Guid.NewGuid():N}",
            tenantId,
            normalized.Name!,
            normalized.Workload!,
            normalized.Framework!,
            normalized.CpuCores,
            normalized.MemoryMb,
            normalized.AcceleratorUnits,
            normalized.GpuCount,
            normalized.VramMb,
            normalized.MatrixSize,
            normalized.Threads,
            StatusFor(plan),
            plan.Id,
            plan.Reasons,
            plan.PlanJson,
            now,
            now,
            now);
        store.InsertEnvironment(environment);
        logger.LogInformation(
            "AI environment {EnvironmentId} created as {Status}",
            environment.Id,
            environment.Status);
        return environment;
    }

    public async Task<AiEnvironment> ValidateAsync(
        string tenantId,
        string id,
        CancellationToken cancellationToken)
    {
        var environment = store.GetEnvironment(id, tenantId)
            ?? throw new EnvironmentNotFoundException($"unknown environment: {id}");
        var plan = await planner.PlanAsync(
            tenantId,
            PlanRequest(environment),
            cancellationToken);
        var updated = environment with
        {
            Status = StatusFor(plan),
            PlanId = plan.Id,
            Reasons = plan.Reasons,
            PlanJson = plan.PlanJson,
            UpdatedAt = DateTimeOffset.UtcNow,
            ValidatedAt = DateTimeOffset.UtcNow,
        };
        store.UpdateEnvironment(updated);
        logger.LogInformation(
            "AI environment {EnvironmentId} revalidated as {Status}",
            updated.Id,
            updated.Status);
        return updated;
    }

    public void Delete(string tenantId, string id)
    {
        var environment = store.GetEnvironment(id, tenantId)
            ?? throw new EnvironmentNotFoundException($"unknown environment: {id}");
        var activeJobs = store.CountJobsForEnvironment(tenantId, environment.Id, activeOnly: true);
        if (activeJobs > 0)
        {
            throw new EnvironmentConflictException(
                $"environment {environment.Id} has {activeJobs} queued or running job(s)");
        }
        store.DeleteEnvironment(environment.Id, tenantId);
        logger.LogInformation("AI environment {EnvironmentId} deleted", environment.Id);
    }

    public Job QueueJob(string tenantId, string id, EnvironmentRunRequest request)
    {
        var environment = store.GetEnvironment(id, tenantId)
            ?? throw new EnvironmentNotFoundException($"unknown environment: {id}");
        if (environment.Status != EnvironmentStatus.Configured)
        {
            throw new EnvironmentConflictException(
                $"environment {environment.Id} is {environment.Status}; validate it before running jobs");
        }

        var name = (request.Name ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            name = $"{environment.Name} run";
        }
        if (name.Length > 80)
        {
            throw new EnvironmentRequestException("job name must be at most 80 characters");
        }

        var job = new Job(
            $"job-{Guid.NewGuid():N}",
            tenantId,
            name,
            "training",
            string.Empty,
            null,
            JobStatus.Queued,
            0,
            DateTimeOffset.UtcNow,
            null,
            null,
            0,
            null,
            null,
            environment.Id);
        store.InsertJob(job);
        logger.LogInformation(
            "Job {JobId} queued for environment {EnvironmentId}",
            job.Id,
            environment.Id);
        return job;
    }

    private static EnvironmentRequest Validate(EnvironmentRequest request, string name)
    {
        var workload = (request.Workload ?? string.Empty).Trim();
        var framework = (request.Framework ?? string.Empty).Trim();
        if (workload.Length == 0)
        {
            throw new EnvironmentRequestException("workload is required");
        }
        if (framework.Length == 0)
        {
            throw new EnvironmentRequestException("framework is required");
        }
        if (request.CpuCores is < 1 or > 4096)
        {
            throw new EnvironmentRequestException("cpuCores must be between 1 and 4096");
        }
        if (request.MemoryMb is < 1 or > 16_777_216)
        {
            throw new EnvironmentRequestException("memoryMb must be between 1 and 16777216");
        }
        if (request.AcceleratorUnits is < 0 or > 1024)
        {
            throw new EnvironmentRequestException("acceleratorUnits must be between 0 and 1024");
        }
        if (request.GpuCount is < 0 or > 64)
        {
            throw new EnvironmentRequestException("gpuCount must be between 0 and 64");
        }
        if (request.VramMb is < 0 or > 16_777_216)
        {
            throw new EnvironmentRequestException("vramMb must be between 0 and 16777216");
        }
        if (request.MatrixSize is < 2 or > 2048)
        {
            throw new EnvironmentRequestException("matrixSize must be between 2 and 2048");
        }
        if (request.Threads is < 1 or > 4096)
        {
            throw new EnvironmentRequestException("threads must be between 1 and 4096");
        }
        return request with
        {
            Name = name,
            Workload = workload,
            Framework = framework,
        };
    }

    private static string NormalizeName(string? value)
    {
        var name = (value ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            throw new EnvironmentRequestException("name is required");
        }
        if (name.Length > 80)
        {
            throw new EnvironmentRequestException("name must be at most 80 characters");
        }
        return name;
    }

    private static ComputePlanRequest PlanRequest(EnvironmentRequest request) =>
        new(
            request.Name ?? string.Empty,
            request.Workload ?? string.Empty,
            request.Framework ?? string.Empty,
            request.CpuCores,
            request.MemoryMb,
            request.AcceleratorUnits,
            request.GpuCount,
            request.VramMb);

    private static ComputePlanRequest PlanRequest(AiEnvironment environment) =>
        new(
            environment.Name,
            environment.Workload,
            environment.Framework,
            environment.CpuCores,
            environment.MemoryMb,
            environment.AcceleratorUnits,
            environment.GpuCount,
            environment.VramMb);

    private static string StatusFor(ComputePlan plan) =>
        plan.Status == ComputePlanStatus.Feasible
            ? EnvironmentStatus.Configured
            : EnvironmentStatus.Rejected;
}
