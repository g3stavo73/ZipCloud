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

public enum ProviderInstanceState
{
    Healthy,
    Lost,
    Unknown,
}

public static class Catalog
{
    public static readonly IReadOnlyList<Profile> Profiles =
    [
        new("gpu-rtx4090", "RTX 4090", "RTX 4090", 24, "16 vCPU", 64, 1024, 0.69m, "eu-west-1"),
        new("gpu-rtx3090", "RTX 3090", "RTX 3090", 24, "12 vCPU", 48, 750, 0.44m, "eu-west-1"),
        new("gpu-a100-80", "A100 80 GB", "A100 SXM", 80, "32 vCPU", 128, 2048, 1.89m, "eu-central-1"),
        new("cpu-build", "Build node", "No GPU", 0, "32 vCPU", 128, 2048, 0.19m, "eu-west-1"),
    ];

    public static Profile? FindProfile(string id) =>
        Profiles.FirstOrDefault(profile =>
            string.Equals(profile.Id, id, StringComparison.OrdinalIgnoreCase));
}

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
    string? ProfileId,
    string? AllocationId,
    string? EnvironmentId = null);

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
    string? LastError,
    string? ResultJson = null,
    string? EnvironmentId = null);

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

public sealed record User(
    string Id,
    string TenantId,
    string Provider,
    string Subject,
    string Email,
    string Name,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastLoginAt);

public sealed record UserDto(
    string Id,
    string Email,
    string Name,
    string Provider,
    string TenantId);

public sealed record RefreshTokenRecord(
    string Id,
    string UserId,
    string TokenHash,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? RevokedAt);

public sealed record AuthResponse(string AccessToken, int ExpiresIn, UserDto User);

public sealed record AuthProvider(string Id, string Label, bool Enabled);

public sealed record AuthConfig(IReadOnlyList<AuthProvider> Providers, bool DevLoginEnabled);

public sealed record DevLoginRequest(string Email, string Name);

public sealed record ProviderStatus(
    string Name,
    bool Available,
    bool Configured,
    DateTimeOffset? LastCheckedAt,
    string? LastError,
    int ConsecutiveFailures);

public sealed record ProvisionedBy(string Provider, ProviderProvisionResult Result, IReadOnlyList<string> Attempted);
