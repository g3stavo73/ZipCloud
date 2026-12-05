namespace ZipCloud.Control;

public sealed record EnvironmentRequest(
    string? Name,
    string? Workload,
    string? Framework,
    int CpuCores,
    long MemoryMb,
    int AcceleratorUnits,
    int GpuCount,
    int VramMb,
    int MatrixSize,
    int Threads);

public sealed record EnvironmentRunRequest(string? Name);

public sealed record AiEnvironment(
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
    int MatrixSize,
    int Threads,
    string Status,
    string PlanId,
    IReadOnlyList<string> Reasons,
    string PlanJson,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ValidatedAt);

public sealed record EnvironmentDto(
    string Id,
    string Name,
    string Workload,
    string Framework,
    int CpuCores,
    long MemoryMb,
    int AcceleratorUnits,
    int GpuCount,
    int VramMb,
    int MatrixSize,
    int Threads,
    string Status,
    string PlanId,
    IReadOnlyList<string> Reasons,
    string PlanJson,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ValidatedAt);

public static class EnvironmentStatus
{
    public const string Configured = "configured";
    public const string Rejected = "rejected";
}
