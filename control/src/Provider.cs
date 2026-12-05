namespace ZipCloud.Control;

public sealed record ProviderProvisionResult(string InstanceId, string Status);

public interface IMachineProvider
{
    string Name { get; }

    Task<ProviderProvisionResult> ProvisionAsync(
        Profile profile,
        Allocation allocation,
        CancellationToken cancellationToken);

    Task StopAsync(Allocation allocation, CancellationToken cancellationToken);
}

/// <summary>
/// Development adapter. It records an allocation and returns a synthetic instance id;
/// it does not rent or contact a cloud provider.
/// </summary>
public sealed class LocalDevelopmentProvider : IMachineProvider
{
    public string Name => "local-development";

    public Task<ProviderProvisionResult> ProvisionAsync(
        Profile profile,
        Allocation allocation,
        CancellationToken cancellationToken) =>
        Task.FromResult(new ProviderProvisionResult($"local-{allocation.Id}", AllocationStatus.Running));

    public Task StopAsync(Allocation allocation, CancellationToken cancellationToken) =>
        Task.CompletedTask;
}

public static class Providers
{
    public static IMachineProvider Create(string? configuredName) =>
        (configuredName ?? "local").Trim().ToLowerInvariant() switch
        {
            "local" or "local-development" => new LocalDevelopmentProvider(),
            var name => throw new InvalidOperationException(
                $"Unknown ZIPCLOUD_PROVIDER '{name}'. Supported values: local."),
        };
}
