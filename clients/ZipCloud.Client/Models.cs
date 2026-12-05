namespace ZipCloud.Client;

public sealed record HealthResponse(
    string Service,
    string Status,
    string Version,
    bool AuthRequired,
    IReadOnlyList<ProviderStatus> Providers);

public sealed record AuthProvider(string Id, string Label, bool Enabled);

public sealed record AuthConfig(
    IReadOnlyList<AuthProvider> Providers,
    bool DevLoginEnabled);

public sealed record User(
    string Id,
    string Email,
    string Name,
    string Provider,
    string TenantId);

public sealed record AuthResponse(string AccessToken, int ExpiresIn, User User);

public sealed record Profile(
    string Id,
    string Name,
    string Gpu,
    int VramGb,
    string Cpu,
    int RamGb,
    int StorageGb,
    decimal HourlyRate,
    string Region,
    bool Available);

public sealed record Allocation(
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
    string? LastError)
{
    public bool IsActive => Status is "starting" or "running" or "stopping";

    public string StatusLabel => Status.Length == 0
        ? "Unknown"
        : char.ToUpperInvariant(Status[0]) + Status[1..];
}

public sealed record Job(
    string Id,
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
    string? LastError)
{
    public bool CanCancel => Status is "queued" or "running";

    public bool CanRetry => Status is "failed" or "cancelled" or "completed";

    public string ProgressLabel => $"{Math.Round(Progress * 100):0}%";
}

public sealed record NewJobRequest(
    string Name,
    string Kind,
    string ProfileId,
    string? AllocationId);

public sealed record UsagePoint(
    string Date,
    string Label,
    double Hours,
    decimal Cost,
    int Jobs);

public sealed record ProviderStatus(
    string Name,
    bool Available,
    bool Configured,
    DateTimeOffset? LastCheckedAt,
    string? LastError,
    int ConsecutiveFailures)
{
    public string StateLabel => !Configured
        ? "Not configured"
        : Available
            ? "Available"
            : "Unavailable";

    public string Detail => !Configured
        ? "Set credentials in the control plane"
        : LastCheckedAt is null
            ? "Awaiting first check"
            : $"Checked {LastCheckedAt.Value.ToLocalTime():HH:mm:ss}";
}
