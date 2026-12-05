namespace ZipCloud.Control;

public sealed record AvanTComputePool(
    string Id,
    string Kind,
    string Unit,
    string Backend,
    string Source,
    string PhysicalSource,
    long TotalUnits,
    long AvailableUnits,
    bool Available,
    IReadOnlyList<string> Workloads,
    IReadOnlyList<string> FrameworkAdapters,
    string Detail);

public sealed record AvanTMemoryPool(
    string Id,
    string Domain,
    string Source,
    long TotalBytes,
    long AvailableBytes,
    bool Available,
    bool Virtualized,
    string Detail);

public sealed record AvanTFrameworkAdapter(
    string Id,
    string Status,
    string Detail);

public sealed record AvanTFabric(
    string Schema,
    DateTimeOffset GeneratedAt,
    long LogicalCores,
    long HostMemoryTotalBytes,
    long HostMemoryAvailableBytes,
    IReadOnlyList<AvanTComputePool> ComputePools,
    IReadOnlyList<AvanTMemoryPool> MemoryPools,
    IReadOnlyList<AvanTFrameworkAdapter> FrameworkAdapters,
    IReadOnlyList<string> Workloads,
    bool DistributedExecution,
    bool Reservations,
    bool Cancellation,
    string Telemetry,
    IReadOnlyList<string> Limitations);

public sealed record AvanTPlanQuery(
    string Workload,
    string Framework,
    int CpuCores,
    long RamMb,
    int GpuCount,
    int VramMb);

public sealed record AvanTPlan(
    string Schema,
    bool Feasible,
    IReadOnlyList<string> Reasons,
    IReadOnlyList<string> Warnings,
    string Json);

public sealed record ComputePlanRequest(
    string Name,
    string Workload,
    string Framework,
    int CpuCores,
    long MemoryMb,
    int AcceleratorUnits,
    int GpuCount,
    int VramMb);

public sealed record ComputePlan(
    string Id,
    string TenantId,
    string Name,
    string Workload,
    string Framework,
    int CpuCores,
    long MemoryMb,
    int AcceleratorUnits,
    int GpuCount,
    int VramMb,
    string Status,
    IReadOnlyList<string> Reasons,
    string PlanJson,
    DateTimeOffset CreatedAt);

public sealed record ComputePlanDto(
    string Id,
    string Name,
    string Workload,
    string Framework,
    int CpuCores,
    long MemoryMb,
    int AcceleratorUnits,
    int GpuCount,
    int VramMb,
    string Status,
    IReadOnlyList<string> Reasons,
    string PlanJson,
    DateTimeOffset CreatedAt);

public sealed record ComputeCapacityDto(
    string Schema,
    DateTimeOffset GeneratedAt,
    string Source,
    string AvantSchema,
    long LogicalCores,
    long HostMemoryTotalBytes,
    long HostMemoryAvailableBytes,
    IReadOnlyList<AvanTComputePool> ComputePools,
    IReadOnlyList<AvanTMemoryPool> MemoryPools,
    IReadOnlyList<AvanTFrameworkAdapter> FrameworkAdapters,
    IReadOnlyList<string> Workloads,
    bool DistributedExecution,
    bool Reservations,
    bool Cancellation,
    string Telemetry,
    IReadOnlyList<string> Limitations);

public static class ComputePlanStatus
{
    public const string Feasible = "feasible";
    public const string Rejected = "rejected";
}

public static class ComputeCatalog
{
    public const string CpuMatmulWorkload = "cpu-matmul";
    public const string NativeCliFramework = "native-cli";
    public const string EnvironmentSchema = "zipcloud.environments/v1";

    public static readonly IReadOnlyList<string> Workloads = [CpuMatmulWorkload];
    public static readonly IReadOnlyList<string> Frameworks = [NativeCliFramework];
    public static readonly IReadOnlyList<string> AvanTContracts =
    [
        "avant.capabilities/v1",
        "avant.fabric/v1",
        "avant.plan/v1",
        "avant.execution/v1",
    ];
}
