using System.Collections.ObjectModel;
using ZipCloud.Client;

namespace ZipCloud.ConsoleApp.ViewModels;

public sealed class LoginViewModel : ObservableObject
{
    private readonly ZipCloudApiClient _api;
    private readonly Func<Task> _onSignedIn;
    private string _baseUrl;
    private string _email = "operator@example.com";
    private string _name = "Operator";
    private string _apiKey = string.Empty;
    private string _status = "Connecting to the control plane…";
    private bool _isBusy;
    private bool _devLoginEnabled;

    public LoginViewModel(ZipCloudApiClient api, Func<Task> onSignedIn)
    {
        _api = api;
        _onSignedIn = onSignedIn;
        _baseUrl = api.BaseUrl;
        SignInCommand = new AsyncCommand(SignInAsync, () => !IsBusy, ShowError);
        ApiKeyCommand = new AsyncCommand(SignInWithApiKeyAsync, () => !IsBusy, ShowError);
        _ = InitializeAsync();
    }

    public string BaseUrl
    {
        get => _baseUrl;
        set => Set(ref _baseUrl, value);
    }

    public string Email
    {
        get => _email;
        set => Set(ref _email, value);
    }

    public string Name
    {
        get => _name;
        set => Set(ref _name, value);
    }

    public string ApiKey
    {
        get => _apiKey;
        set => Set(ref _apiKey, value);
    }

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (Set(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsNotBusy));
                SignInCommand.RaiseCanExecuteChanged();
                ApiKeyCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsNotBusy => !IsBusy;

    public bool DevLoginEnabled
    {
        get => _devLoginEnabled;
        private set => Set(ref _devLoginEnabled, value);
    }

    public ObservableCollection<AuthProvider> Providers { get; } = [];

    public string ProvidersLabel => Providers.Count == 0
        ? "Microsoft and Google sign-in are available in the web console."
        : "Web sign-in: " + string.Join(" · ", Providers.Select(provider => provider.Label));

    public AsyncCommand SignInCommand { get; }

    public AsyncCommand ApiKeyCommand { get; }

    public static string DefaultBaseUrl =>
        OperatingSystem.IsAndroid() ? "http://10.0.2.2:5080" : "http://localhost:5080";

    private async Task InitializeAsync()
    {
        try
        {
            _api.SetBaseAddress(BaseUrl);
            var health = await _api.GetHealthAsync();
            var config = await _api.GetAuthConfigAsync();
            Providers.Clear();
            foreach (var provider in config.Providers.Where(provider => provider.Enabled))
            {
                Providers.Add(provider);
            }

            DevLoginEnabled = config.DevLoginEnabled;
            OnPropertyChanged(nameof(ProvidersLabel));
            Status = config.DevLoginEnabled
                ? $"Connected to control plane {health.Version}. Development sign-in is enabled."
                : $"Connected to control plane {health.Version}. Use the web console or an API key.";
        }
        catch (Exception error)
        {
            Status = $"Cannot reach the control plane. {error.Message}";
        }
    }

    private async Task SignInAsync()
    {
        IsBusy = true;
        Status = "Signing in…";
        try
        {
            _api.SetBaseAddress(BaseUrl);
            var config = await _api.GetAuthConfigAsync();
            if (!config.DevLoginEnabled)
            {
                Status = "Development sign-in is disabled on this control plane. Use the web console or an API key.";
                return;
            }

            await _api.DevLoginAsync(Email.Trim(), Name.Trim());
            await _onSignedIn();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task SignInWithApiKeyAsync()
    {
        if (string.IsNullOrWhiteSpace(ApiKey))
        {
            Status = "Enter an API key first.";
            return;
        }

        IsBusy = true;
        Status = "Validating API key…";
        try
        {
            _api.SetBaseAddress(BaseUrl);
            _api.SetApiKey(ApiKey);
            await _api.ValidateApiKeyAsync();
            await _onSignedIn();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ShowError(Exception error)
    {
        Status = error.Message;
        IsBusy = false;
    }
}
