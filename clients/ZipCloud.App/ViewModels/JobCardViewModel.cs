using ZipCloud.Client;

namespace ZipCloud.ConsoleApp.ViewModels;

public sealed class JobCardViewModel(
    Job job,
    Func<Job, Task> cancel,
    Func<Job, Task> retry) : ObservableObject
{
    public Job Job { get; } = job;

    public string Name => Job.Name;

    public string Kind => Job.Kind;

    public string Status => Job.Status.Length == 0
        ? "Unknown"
        : char.ToUpperInvariant(Job.Status[0]) + Job.Status[1..];

    public double ProgressPercent => Math.Clamp(Job.Progress * 100, 0, 100);

    public string ProgressLabel => $"{ProgressPercent:0}%";

    public string QueuedLabel => $"Queued {Job.QueuedAt.ToLocalTime():MMM d, HH:mm}";

    public string CostLabel => $"${Job.Cost:0.00}";

    public bool CanCancel => Job.CanCancel;

    public bool CanRetry => Job.CanRetry;

    public AsyncCommand CancelCommand { get; } = new(
        () => cancel(job),
        () => job.CanCancel,
        onError: _ => { });

    public AsyncCommand RetryCommand { get; } = new(
        () => retry(job),
        () => job.CanRetry,
        onError: _ => { });
}
