using ZipCloud.Client;

namespace ZipCloud.ConsoleApp.ViewModels;

public sealed class AllocationCardViewModel(
    Allocation allocation,
    Func<Allocation, Task> stop) : ObservableObject
{
    public Allocation Allocation { get; } = allocation;

    public string Name => Allocation.Name;

    public string Status => Allocation.StatusLabel;

    public string Provider => Allocation.Provider;

    public string Gpu => Allocation.Gpu;

    public string Region => Allocation.Region;

    public string RateLabel => $"${Allocation.HourlyRate:0.00}/hr";

    public string StartedLabel => Allocation.StartedAt is null
        ? "Provisioning"
        : $"Started {Allocation.StartedAt.Value.ToLocalTime():HH:mm}";

    public bool IsActive => Allocation.IsActive;

    public bool CanStop => IsActive;

    public string? LastError => Allocation.LastError;

    public AsyncCommand StopCommand { get; } = new(
        () => stop(allocation),
        () => allocation.IsActive,
        onError: _ => { });
}
