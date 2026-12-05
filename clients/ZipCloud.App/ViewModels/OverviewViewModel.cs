using System.Collections.ObjectModel;
using ZipCloud.Client;

namespace ZipCloud.ConsoleApp.ViewModels;

public sealed class OverviewViewModel(ZipCloudApiClient api) : ObservableObject
{
    private int _activeMachines;
    private double _gpuHoursToday;
    private decimal _spendToday;
    private int _jobsRunning;
    private string _status = "Loading overview…";
    private string _usageSummary = "No usage in this window";

    public ObservableCollection<UsageBarViewModel> Usage { get; } = [];

    public ObservableCollection<Job> RecentJobs { get; } = [];

    public int ActiveMachines
    {
        get => _activeMachines;
        private set => Set(ref _activeMachines, value);
    }

    public double GpuHoursToday
    {
        get => _gpuHoursToday;
        private set => Set(ref _gpuHoursToday, value);
    }

    public decimal SpendToday
    {
        get => _spendToday;
        private set => Set(ref _spendToday, value);
    }

    public int JobsRunning
    {
        get => _jobsRunning;
        private set => Set(ref _jobsRunning, value);
    }

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public string UsageSummary
    {
        get => _usageSummary;
        private set => Set(ref _usageSummary, value);
    }

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var allocations = await api.GetAllocationsAsync(cancellationToken: cancellationToken);
        var jobs = await api.GetJobsAsync(cancellationToken);
        var usage = await api.GetUsageAsync(cancellationToken);
        var today = usage.LastOrDefault();

        ActiveMachines = allocations.Count(allocation => allocation.IsActive);
        GpuHoursToday = today?.Hours ?? 0;
        SpendToday = today?.Cost ?? 0;
        JobsRunning = jobs.Count(job => job.Status == "running");

        Usage.Clear();
        var max = Math.Max(0.01m, usage.Count == 0 ? 0.01m : usage.Max(point => point.Cost));
        UsageSummary = usage.Count == 0
            ? "No usage in this window"
            : $"peak ${max:0.00} · {usage[0].Label} – {usage[^1].Label}";
        foreach (var point in usage)
        {
            var day = DateTime.TryParse(point.Date, out var date)
                ? date.Day.ToString()
                : point.Label;
            Usage.Add(new UsageBarViewModel(
                day,
                (double)Math.Max(0.04m, point.Cost / max) * 88,
                point.Cost,
                point.Jobs));
        }

        RecentJobs.Clear();
        foreach (var job in jobs.OrderByDescending(job => job.QueuedAt).Take(5))
        {
            RecentJobs.Add(job);
        }

        Status = allocations.Count == 0
            ? "No machines are running. Start a profile from Machines."
            : $"{ActiveMachines} active machine{(ActiveMachines == 1 ? string.Empty : "s")} across the fleet.";
    }
}

public sealed record UsageBarViewModel(string Day, double Height, decimal Cost, int Jobs)
{
    public string Caption => Cost == 0 ? "—" : $"${Cost:0.00}";
}
