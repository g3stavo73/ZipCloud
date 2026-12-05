namespace ZipCloud.Control;

public sealed class ComputeRequestException(string message) : Exception(message);

/// <summary>
/// Turns an AI resource request into a durable plan. Unsupported logical
/// resources are rejected explicitly; they are never silently mapped to CPU.
/// </summary>
public sealed class ComputePlanner(
    Store store,
    IAvanTComputeProbe probe,
    ILogger<ComputePlanner> logger)
{
    public async Task<ComputePlan> PlanAsync(
        string tenantId,
        ComputePlanRequest request,
        CancellationToken cancellationToken)
    {
        var name = (request.Name ?? string.Empty).Trim();
        var workload = (request.Workload ?? string.Empty).Trim();
        var framework = (request.Framework ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            throw new ComputeRequestException("name is required");
        }
        if (name.Length > 80)
        {
            throw new ComputeRequestException("name must be at most 80 characters");
        }
        if (workload.Length == 0)
        {
            throw new ComputeRequestException("workload is required");
        }
        if (framework.Length == 0)
        {
            throw new ComputeRequestException("framework is required");
        }
        if (request.CpuCores is < 1 or > 4096)
        {
            throw new ComputeRequestException("cpuCores must be between 1 and 4096");
        }
        if (request.MemoryMb is < 1 or > 16_777_216)
        {
            throw new ComputeRequestException("memoryMb must be between 1 and 16777216");
        }
        if (request.AcceleratorUnits is < 0 or > 1024)
        {
            throw new ComputeRequestException("acceleratorUnits must be between 0 and 1024");
        }
        if (request.GpuCount is < 0 or > 64)
        {
            throw new ComputeRequestException("gpuCount must be between 0 and 64");
        }
        if (request.VramMb is < 0 or > 16_777_216)
        {
            throw new ComputeRequestException("vramMb must be between 0 and 16777216");
        }

        var reasons = new List<string>();
        if (!ComputeCatalog.Workloads.Contains(workload, StringComparer.Ordinal))
        {
            reasons.Add(
                $"workload '{workload}' is not implemented; supported: {string.Join(", ", ComputeCatalog.Workloads)}");
        }
        if (!ComputeCatalog.Frameworks.Contains(framework, StringComparer.Ordinal))
        {
            reasons.Add(
                $"framework '{framework}' has no adapter; supported: {string.Join(", ", ComputeCatalog.Frameworks)}");
        }
        if (request.AcceleratorUnits > 0)
        {
            reasons.Add(
                "artificial accelerator units were requested, but no accelerator backend is available; " +
                "the request was not mapped to CPU");
        }

        if (reasons.Count > 0)
        {
            return Persist(
                tenantId,
                name,
                workload,
                framework,
                request,
                ComputePlanStatus.Rejected,
                reasons,
                string.Empty);
        }

        var plan = await probe.PlanAsync(
            new AvanTPlanQuery(
                workload,
                framework,
                request.CpuCores,
                request.MemoryMb,
                request.GpuCount,
                request.VramMb),
            cancellationToken);
        var status = plan.Feasible
            ? ComputePlanStatus.Feasible
            : ComputePlanStatus.Rejected;
        var planReasons = plan.Reasons.Count > 0
            ? plan.Reasons
            : ["AvanT rejected the plan without a reason."];
        logger.LogInformation(
            "Compute plan {Status} for {Workload} on {Cores} cores",
            status,
            workload,
            request.CpuCores);
        return Persist(
            tenantId,
            name,
            workload,
            framework,
            request,
            status,
            planReasons,
            plan.Json);
    }

    private ComputePlan Persist(
        string tenantId,
        string name,
        string workload,
        string framework,
        ComputePlanRequest request,
        string status,
        IReadOnlyList<string> reasons,
        string planJson)
    {
        var plan = new ComputePlan(
            $"plan-{Guid.NewGuid():N}",
            tenantId,
            name,
            workload,
            framework,
            request.CpuCores,
            request.MemoryMb,
            request.AcceleratorUnits,
            request.GpuCount,
            request.VramMb,
            status,
            reasons,
            planJson,
            DateTimeOffset.UtcNow);
        store.InsertComputePlan(plan);
        return plan;
    }
}
