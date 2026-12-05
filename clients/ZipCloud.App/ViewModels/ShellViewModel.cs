using ZipCloud.Client;

namespace ZipCloud.ConsoleApp.ViewModels;

public sealed class ShellViewModel : ObservableObject
{
    private readonly ZipCloudApiClient _api;
    private string _status = "Loading live workspace…";
    private bool _isBusy;

    public ShellViewModel(ZipCloudApiClient api, Func<Task> signOut)
    {
        _api = api;
        Overview = new OverviewViewModel(api);
        Machines = new MachinesViewModel(api);
        Jobs = new JobsViewModel(api);
        Settings = new SettingsViewModel(api, signOut);
        RefreshCommand = new AsyncCommand(RefreshAsync, () => !IsBusy, error => Status = error.Message);
        _ = RefreshAsync();
    }

    public string UserName => _api.User?.Name ?? "Operator";

    public string UserEmail => _api.User?.Email ?? "local workspace";

    public string Initials
    {
        get
        {
            var parts = UserName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return string.Concat(parts.Take(2).Select(part => char.ToUpperInvariant(part[0])));
        }
    }

    public OverviewViewModel Overview { get; }

    public MachinesViewModel Machines { get; }

    public JobsViewModel Jobs { get; }

    public SettingsViewModel Settings { get; }

    public AsyncCommand RefreshCommand { get; }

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
                RefreshCommand.RaiseCanExecuteChanged();
            }
        }
    }

    private async Task RefreshAsync()
    {
        IsBusy = true;
        Status = "Refreshing live workspace…";
        try
        {
            await Overview.LoadAsync();
            await Machines.LoadAsync();
            await Jobs.LoadAsync();
            await Settings.LoadAsync();
            Status = "Live workspace up to date.";
        }
        catch (Exception error)
        {
            Status = error.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
