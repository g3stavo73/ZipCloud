namespace ZipCloud.Control;

public sealed class ProviderUnavailableException : Exception
{
    public ProviderUnavailableException(string message, IReadOnlyList<string> attempted)
        : base(message)
    {
        Attempted = attempted;
    }

    public IReadOnlyList<string> Attempted { get; }
}

public sealed class ProviderRegistry : IDisposable
{
    private static readonly TimeSpan FailureCooldown = TimeSpan.FromSeconds(30);
    private readonly object _gate = new();
    private readonly List<ProviderState> _states;
    private readonly ILogger<ProviderRegistry> _logger;

    public ProviderRegistry(
        IEnumerable<IMachineProvider> providers,
        ILogger<ProviderRegistry> logger)
    {
        _logger = logger;
        _states = providers.Select(provider => new ProviderState(provider)).ToList();
        if (_states.Count == 0)
        {
            throw new InvalidOperationException("At least one machine provider is required.");
        }
    }

    public IReadOnlyList<ProviderStatus> Statuses
    {
        get
        {
            lock (_gate)
            {
                return _states.Select(state => state.ToStatus()).ToArray();
            }
        }
    }

    public IMachineProvider? GetProvider(string name) =>
        Snapshot()
            .FirstOrDefault(state =>
                string.Equals(state.Provider.Name, name, StringComparison.OrdinalIgnoreCase))
            ?.Provider;

    public ProviderStatus? GetStatus(string name) =>
        Snapshot()
            .FirstOrDefault(state =>
                string.Equals(state.Provider.Name, name, StringComparison.OrdinalIgnoreCase))
            ?.ToStatus();

    public async Task<ProvisionedBy> ProvisionAsync(
        Profile profile,
        Allocation allocation,
        CancellationToken cancellationToken,
        IReadOnlyCollection<string>? excludeProviders = null)
    {
        var attempted = new List<string>();
        foreach (var state in Snapshot())
        {
            if (excludeProviders?.Any(name =>
                    string.Equals(name, state.Provider.Name, StringComparison.OrdinalIgnoreCase)) == true)
            {
                continue;
            }

            if (!state.Provider.IsConfigured)
            {
                state.RecordFailure("provider is not configured");
                continue;
            }

            if (!state.CanAttempt)
            {
                continue;
            }

            attempted.Add(state.Provider.Name);
            try
            {
                var result = await state.Provider.ProvisionAsync(profile, allocation, cancellationToken);
                state.RecordSuccess();
                return new ProvisionedBy(state.Provider.Name, result, attempted);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                state.RecordFailure(error.Message);
                _logger.LogWarning(
                    error,
                    "Provider {Provider} could not provision allocation {AllocationId}; trying the next provider",
                    state.Provider.Name,
                    allocation.Id);
            }
        }

        throw new ProviderUnavailableException(
            $"No configured provider could provision profile '{profile.Id}'.",
            attempted);
    }

    public async Task StopAsync(Allocation allocation, CancellationToken cancellationToken)
    {
        var state = Snapshot().FirstOrDefault(item =>
            string.Equals(item.Provider.Name, allocation.Provider, StringComparison.OrdinalIgnoreCase));
        if (state is null)
        {
            throw new InvalidOperationException(
                $"Provider '{allocation.Provider}' is no longer registered.");
        }

        try
        {
            await state.Provider.StopAsync(allocation, cancellationToken);
            state.RecordSuccess();
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            state.RecordFailure(error.Message);
            throw;
        }
    }

    public async Task RefreshHealthAsync(CancellationToken cancellationToken)
    {
        foreach (var state in Snapshot())
        {
            if (!state.Provider.IsConfigured)
            {
                state.RecordFailure("provider is not configured");
                continue;
            }

            try
            {
                var healthy = await state.Provider.CheckHealthAsync(cancellationToken);
                if (healthy)
                {
                    state.RecordSuccess();
                }
                else
                {
                    state.RecordFailure("health check failed");
                }
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                state.RecordFailure(error.Message);
                _logger.LogWarning(error, "Provider {Provider} health check failed", state.Provider.Name);
            }
        }
    }

    public void Dispose()
    {
        foreach (var state in Snapshot())
        {
            if (state.Provider is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }
    }

    private ProviderState[] Snapshot()
    {
        lock (_gate)
        {
            return _states.ToArray();
        }
    }

    private sealed class ProviderState(IMachineProvider provider)
    {
        private readonly object _gate = new();
        private bool _available;
        private DateTimeOffset? _lastCheckedAt;
        private string? _lastError;
        private int _consecutiveFailures;
        private DateTimeOffset _cooldownUntil;

        public IMachineProvider Provider { get; } = provider;

        public bool CanAttempt
        {
            get
            {
                lock (_gate)
                {
                    return _available || DateTimeOffset.UtcNow >= _cooldownUntil;
                }
            }
        }

        public void RecordSuccess()
        {
            lock (_gate)
            {
                _available = true;
                _consecutiveFailures = 0;
                _lastError = null;
                _lastCheckedAt = DateTimeOffset.UtcNow;
            }
        }

        public void RecordFailure(string error)
        {
            lock (_gate)
            {
                _available = false;
                _consecutiveFailures++;
                _lastError = error.Length <= 300 ? error : error[..300];
                _lastCheckedAt = DateTimeOffset.UtcNow;
                _cooldownUntil = DateTimeOffset.UtcNow + FailureCooldown;
            }
        }

        public ProviderStatus ToStatus()
        {
            lock (_gate)
            {
                return new ProviderStatus(
                    Provider.Name,
                    _available,
                    Provider.IsConfigured,
                    _lastCheckedAt,
                    _lastError,
                    _consecutiveFailures);
            }
        }
    }
}

public sealed class ProviderHealthMonitor(
    ProviderRegistry registry,
    ProviderReconciler reconciler,
    IConfiguration configuration,
    ILogger<ProviderHealthMonitor> logger) : BackgroundService
{
    private bool AutoFailover =>
        !string.Equals(
            configuration["ZIPCLOUD_AUTO_FAILOVER"],
            "false",
            StringComparison.OrdinalIgnoreCase);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await CheckAsync(stoppingToken);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await CheckAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
    }

    private async Task CheckAsync(CancellationToken cancellationToken)
    {
        try
        {
            await registry.RefreshHealthAsync(cancellationToken);
            if (AutoFailover)
            {
                await reconciler.ReconcileAsync(cancellationToken);
            }
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            logger.LogWarning(error, "Provider health monitor failed");
        }
    }
}
