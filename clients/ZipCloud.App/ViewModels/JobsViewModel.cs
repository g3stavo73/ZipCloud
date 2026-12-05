using System.Collections.ObjectModel;
using ZipCloud.Client;

namespace ZipCloud.ConsoleApp.ViewModels;

public sealed class JobsViewModel : ObservableObject
{
    private readonly ZipCloudApiClient _api;
    private string _newJobName = string.Empty;
    private string _selectedKind = "training";
    private Profile? _selectedProfile;
    private string _status = "Loading jobs…";
    private string? _error;

    public ObservableCollection<JobCardViewModel> Jobs { get; } = [];

    public ObservableCollection<Profile> Profiles { get; } = [];

    public IReadOnlyList<string> Kinds { get; } = ["training", "build", "unreal", "render"];

    public JobsViewModel(ZipCloudApiClient api)
    {
        _api = api;
        DispatchCommand = new AsyncCommand(DispatchAsync, onError: error => Error = error.Message);
    }

    public string NewJobName
    {
        get => _newJobName;
        set => Set(ref _newJobName, value);
    }

    public string SelectedKind
    {
        get => _selectedKind;
        set => Set(ref _selectedKind, value);
    }

    public Profile? SelectedProfile
    {
        get => _selectedProfile;
        set => Set(ref _selectedProfile, value);
    }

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

    public AsyncCommand DispatchCommand { get; }

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        Error = null;
        var jobs = await _api.GetJobsAsync(cancellationToken);
        var profiles = await _api.GetProfilesAsync(cancellationToken);

        Profiles.Clear();
        foreach (var profile in profiles)
        {
            Profiles.Add(profile);
        }

        SelectedProfile ??= Profiles.FirstOrDefault();
        Jobs.Clear();
        foreach (var job in jobs.OrderByDescending(job => job.QueuedAt))
        {
            Jobs.Add(new JobCardViewModel(job, CancelAsync, RetryAsync));
        }

        Status = jobs.Count == 0
            ? "The queue is empty. Dispatch a job to get started."
            : $"{jobs.Count} job{(jobs.Count == 1 ? string.Empty : "s")} in the queue.";
    }

    private async Task DispatchAsync()
    {
        if (string.IsNullOrWhiteSpace(NewJobName))
        {
            Status = "Give the job a name first.";
            return;
        }

        if (SelectedProfile is null)
        {
            Status = "Select a profile for the job.";
            return;
        }

        Error = null;
        Status = "Dispatching job…";
        try
        {
            await _api.DispatchJobAsync(new NewJobRequest(
                NewJobName.Trim(),
                SelectedKind,
                SelectedProfile.Id,
                null));
            NewJobName = string.Empty;
            await LoadAsync();
            Status = "Job queued.";
        }
        catch (Exception error)
        {
            Error = error.Message;
            Status = "Dispatch failed.";
        }
    }

    private async Task CancelAsync(Job job)
    {
        try
        {
            await _api.CancelJobAsync(job.Id);
            await LoadAsync();
            Status = "Job cancelled.";
        }
        catch (Exception error)
        {
            Error = error.Message;
        }
    }

    private async Task RetryAsync(Job job)
    {
        try
        {
            await _api.RetryJobAsync(job.Id);
            await LoadAsync();
            Status = "Job queued again.";
        }
        catch (Exception error)
        {
            Error = error.Message;
        }
    }

}
