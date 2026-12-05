namespace ZipCloud.Control;

/// <summary>
/// Moves active allocations off providers that stopped serving them. A provider
/// is considered down after two failed health checks, or immediately when its
/// instance lookup reports a terminated, preempted or missing instance.
/// </summary>
public sealed class ProviderReconciler(
    Store store,
    ProviderRegistry registry,
    string tenantId,
    ILogger<ProviderReconciler> logger)
{
    public async Task ReconcileAsync(CancellationToken cancellationToken)
    {
        var allocations = store.ListAllocations(tenantId)
            .Where(allocation =>
                (allocation.Status is AllocationStatus.Running or AllocationStatus.Starting) &&
                !string.Equals(allocation.Provider, "pending", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        foreach (var allocation in allocations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var profile = Catalog.FindProfile(allocation.ProfileId);
            if (profile is null)
            {
                continue;
            }

            var provider = registry.GetProvider(allocation.Provider);
            var status = registry.GetStatus(allocation.Provider);
            var providerDown = status is null ||
                !status.Configured ||
                (!status.Available && status.ConsecutiveFailures >= 2);

            var state = ProviderInstanceState.Lost;
            if (!providerDown && provider is not null)
            {
                try
                {
                    state = await provider.CheckInstanceAsync(allocation, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception error)
                {
                    logger.LogWarning(
                        error,
                        "Could not inspect {Provider} instance {InstanceId}; leaving allocation {AllocationId} in place",
                        allocation.Provider,
                        allocation.ProviderInstanceId,
                        allocation.Id);
                    state = ProviderInstanceState.Unknown;
                }
            }

            if (!providerDown && state != ProviderInstanceState.Lost)
            {
                continue;
            }

            var reason = providerDown
                ? "provider health check failed"
                : "provider instance is no longer running";
            logger.LogWarning(
                "Allocation {AllocationId} on {Provider} needs a new host: {Reason}",
                allocation.Id,
                allocation.Provider,
                reason);

            if (provider is not null)
            {
                try
                {
                    await provider.StopAsync(allocation, cancellationToken);
                }
                catch (Exception error) when (error is not OperationCanceledException)
                {
                    logger.LogWarning(
                        error,
                        "Could not stop lost {Provider} instance {InstanceId}; provisioning a replacement anyway",
                        allocation.Provider,
                        allocation.ProviderInstanceId);
                }
            }

            try
            {
                var replacement = await registry.ProvisionAsync(
                    profile,
                    allocation,
                    cancellationToken,
                    [allocation.Provider]);
                var moved = allocation with
                {
                    Status = replacement.Result.Status,
                    Provider = replacement.Provider,
                    ProviderInstanceId = replacement.Result.InstanceId,
                    StartedAt = replacement.Result.Status == AllocationStatus.Running
                        ? DateTimeOffset.UtcNow
                        : null,
                    StoppedAt = null,
                    LastError = $"Failed over from {allocation.Provider}: {reason}",
                };
                store.UpdateAllocation(moved);
                logger.LogWarning(
                    "Allocation {AllocationId} moved from {OldProvider} to {NewProvider}",
                    allocation.Id,
                    allocation.Provider,
                    replacement.Provider);
            }
            catch (ProviderUnavailableException error)
            {
                store.UpdateAllocation(allocation with
                {
                    LastError = $"Failover pending: {error.Message}",
                });
                logger.LogWarning(
                    "No healthy provider is available for allocation {AllocationId}; will retry",
                    allocation.Id);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                store.UpdateAllocation(allocation with
                {
                    LastError = "Failover pending: provider provisioning failed",
                });
                logger.LogError(
                    error,
                    "Provider failover failed for allocation {AllocationId}",
                    allocation.Id);
            }
        }
    }
}
