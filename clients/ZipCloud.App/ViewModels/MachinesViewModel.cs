using System.Collections.ObjectModel;
using ZipCloud.Client;

namespace ZipCloud.ConsoleApp.ViewModels;

public sealed class MachinesViewModel(ZipCloudApiClient api) : ObservableObject
{
    private string _status = "Loading machines…";
    private string? _error;

    public ObservableCollection<ProfileCardViewModel> Profiles { get; } = [];

    public ObservableCollection<AllocationCardViewModel> Allocations { get; } = [];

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

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        Error = null;
        var profiles = await api.GetProfilesAsync(cancellationToken);
        var allocations = await api.GetAllocationsAsync(cancellationToken: cancellationToken);

        Profiles.Clear();
        foreach (var profile in profiles)
        {
            Profiles.Add(new ProfileCardViewModel(profile, StartAsync));
        }

        Allocations.Clear();
        foreach (var allocation in allocations.OrderByDescending(allocation => allocation.CreatedAt))
        {
            Allocations.Add(new AllocationCardViewModel(allocation, StopAsync));
        }

        Status = allocations.Count == 0
            ? "No machines yet. Launch a profile to reserve capacity."
            : $"{allocations.Count} machine{(allocations.Count == 1 ? string.Empty : "s")} in this workspace.";
    }

    private async Task StartAsync(Profile profile)
    {
        Error = null;
        Status = $"Launching {profile.Name}…";
        try
        {
            await api.StartMachineAsync(profile.Id);
            await LoadAsync();
            Status = $"{profile.Name} requested. The provider is provisioning it now.";
        }
        catch (Exception error)
        {
            Error = error.Message;
            Status = "Launch failed.";
            throw;
        }
    }

    private async Task StopAsync(Allocation allocation)
    {
        Error = null;
        Status = $"Stopping {allocation.Name}…";
        try
        {
            await api.StopMachineAsync(allocation.Id);
            await LoadAsync();
            Status = $"{allocation.Name} stopped.";
        }
        catch (Exception error)
        {
            Error = error.Message;
            Status = "Stop failed.";
            throw;
        }
    }
}

public sealed class ProfileCardViewModel(Profile profile, Func<Profile, Task> start) : ObservableObject
{
    public Profile Profile { get; } = profile;

    public string Name => Profile.Name;

    public string Gpu => Profile.Gpu;

    public string Spec =>
        $"{Profile.VramGb} GB VRAM · {Profile.Cpu} · {Profile.RamGb} GB RAM · {Profile.StorageGb} GB disk";

    public string Region => Profile.Region;

    public string RateLabel => $"${Profile.HourlyRate:0.00}/hr";

    public AsyncCommand StartCommand { get; } = new(
        () => start(profile),
        onError: _ => { });
}
