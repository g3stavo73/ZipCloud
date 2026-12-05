using ZipCloud.Client;

namespace ZipCloud.ConsoleApp.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private LoginViewModel _login;
    private ShellViewModel? _shell;

    public MainViewModel()
        : this(new ZipCloudApiClient(LoginViewModel.DefaultBaseUrl))
    {
    }

    public MainViewModel(ZipCloudApiClient api)
    {
        Api = api;
        _login = new LoginViewModel(api, OnSignedInAsync);
    }

    public ZipCloudApiClient Api { get; }

    public LoginViewModel Login
    {
        get => _login;
        private set => Set(ref _login, value);
    }

    public ShellViewModel? Shell
    {
        get => _shell;
        private set
        {
            if (Set(ref _shell, value))
            {
                OnPropertyChanged(nameof(IsAuthenticated));
                OnPropertyChanged(nameof(IsSignedOut));
            }
        }
    }

    public bool IsAuthenticated => Shell is not null;

    public bool IsSignedOut => !IsAuthenticated;

    private async Task OnSignedInAsync()
    {
        Shell = new ShellViewModel(Api, SignOutAsync);
        await Task.CompletedTask;
    }

    private async Task SignOutAsync()
    {
        await Api.LogoutAsync();
        Shell = null;
        Login = new LoginViewModel(Api, OnSignedInAsync);
    }
}
