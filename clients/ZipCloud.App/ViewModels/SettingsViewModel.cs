using System.Collections.ObjectModel;
using ZipCloud.Client;

namespace ZipCloud.ConsoleApp.ViewModels;

public sealed class SettingsViewModel : ObservableObject
{
    private readonly ZipCloudApiClient _api;
    private readonly Func<Task> _signOut;
    private string _baseUrl;
    private string _userName;
    private string _userEmail;
    private string _tenantId;
    private string _serverVersion = "—";
    private string _status = "Loading settings…";
    private string? _error;

    public ObservableCollection<ProviderStatus> Providers { get; } = [];

    public SettingsViewModel(ZipCloudApiClient api, Func<Task> signOut)
    {
        _api = api;
        _signOut = signOut;
        _baseUrl = _api.BaseUrl;
        _userName = _api.User?.Name ?? "Operator";
        _userEmail = _api.User?.Email ?? "local workspace";
        _tenantId = _api.User?.TenantId ?? "default";
        RefreshCommand = new AsyncCommand(() => LoadAsync(), onError: error => Error = error.Message);
        SignOutCommand = new AsyncCommand(_signOut, onError: error => Error = error.Message);
    }

    public string BaseUrl
    {
        get => _baseUrl;
        private set => Set(ref _baseUrl, value);
    }

    public string UserName
    {
        get => _userName;
        private set => Set(ref _userName, value);
    }

    public string UserEmail
    {
        get => _userEmail;
        private set => Set(ref _userEmail, value);
    }

    public string TenantId
    {
        get => _tenantId;
        private set => Set(ref _tenantId, value);
    }

    public string ServerVersion
    {
        get => _serverVersion;
        private set => Set(ref _serverVersion, value);
    }

    public string AppVersion => "0.1.0";

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public string? Error
    {
        get => _error;
        private set => Set(ref _error, value);
    }

    public AsyncCommand RefreshCommand { get; }

    public AsyncCommand SignOutCommand { get; }

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        Error = null;
        var health = await _api.GetHealthAsync(cancellationToken);
        var providers = await _api.GetProvidersAsync(cancellationToken);

        BaseUrl = _api.BaseUrl;
        UserName = _api.User?.Name ?? UserName;
        UserEmail = _api.User?.Email ?? UserEmail;
        TenantId = _api.User?.TenantId ?? TenantId;
        ServerVersion = health.Version;

        Providers.Clear();
        foreach (var provider in providers)
        {
            Providers.Add(provider);
        }

        Status = $"Control plane {health.Version} · {providers.Count(provider => provider.Available)} provider{(providers.Count(provider => provider.Available) == 1 ? string.Empty : "s")} available.";
    }
}
