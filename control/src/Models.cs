namespace ZipCloud.Control;

public sealed record Profile(
    string Id,
    string Name,
    string Gpu,
    int VramGb,
    string Cpu,
    int RamGb,
    int StorageGb,
    decimal HourlyRate,
    string Region);

public sealed record Allocation(
    string Id,
    string TenantId,
    string ProfileId,
    string Name,
    string Status,
    string Provider,
    string? ProviderInstanceId,
    string Region,
    string Gpu,
    int VramGb,
    string Cpu,
    int RamGb,
    int StorageGb,
    decimal HourlyRate,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? StoppedAt,
    string? LastError);

public sealed record AllocationDto(
    string Id,
    string ProfileId,
    string Name,
    string Status,
    string Provider,
    string? ProviderInstanceId,
    string Region,
    string Gpu,
    int VramGb,
    string Cpu,
    int RamGb,
    int StorageGb,
    decimal HourlyRate,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? StoppedAt,
    string? LastError);

public sealed record NewJobRequest(
    string Name,
    string Kind,
    string ProfileId,
    string? AllocationId);

public sealed record Job(
    string Id,
    string TenantId,
    string Name,
    string Kind,
    string ProfileId,
    string? AllocationId,
    string Status,
    double Progress,
    DateTimeOffset QueuedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    decimal Cost,
    string? LastError);

public static class AllocationStatus
{
    public const string Starting = "starting";
    public const string Running = "running";
    public const string Stopping = "stopping";
    public const string Stopped = "stopped";
    public const string Failed = "failed";

    public static bool IsActive(string status) =>
        status is Starting or Running or Stopping;
}

public static class JobStatus
{
    public const string Queued = "queued";
    public const string Running = "running";
    public const string Completed = "completed";
    public const string Failed = "failed";
    public const string Cancelled = "cancelled";
}
