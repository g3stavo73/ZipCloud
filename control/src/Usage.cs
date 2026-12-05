using System.Globalization;

namespace ZipCloud.Control;

public sealed record UsageDay(
    string Date,
    string Label,
    double Hours,
    decimal Cost,
    int Jobs);

public static class UsageCalculator
{
    public static IReadOnlyList<UsageDay> Build(
        IEnumerable<Allocation> allocations,
        IEnumerable<Job> jobs,
        DateTimeOffset now,
        int days = 14)
    {
        if (days <= 0)
        {
            return [];
        }

        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var allocationList = allocations.ToArray();
        var jobList = jobs.ToArray();
        var result = new List<UsageDay>(days);

        for (var offset = 0; offset < days; offset++)
        {
            var date = today.AddDays(offset - (days - 1));
            var start = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var end = start.AddDays(1);
            var hours = 0.0;
            var cost = 0m;

            foreach (var allocation in allocationList)
            {
                if (allocation.StartedAt is null)
                {
                    continue;
                }

                var from = allocation.StartedAt.Value > start
                    ? allocation.StartedAt.Value
                    : start;
                DateTimeOffset? until = allocation.StoppedAt;
                if (until is null && AllocationStatus.IsActive(allocation.Status))
                {
                    until = now;
                }
                if (until is null)
                {
                    continue;
                }

                var to = until.Value < end ? until.Value : end;
                if (to <= from)
                {
                    continue;
                }

                var overlapHours = (to - from).TotalHours;
                hours += overlapHours;
                cost += (decimal)overlapHours * allocation.HourlyRate;
            }

            result.Add(new UsageDay(
                date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                date.ToString("MMM d", CultureInfo.InvariantCulture),
                Math.Round(hours, 1),
                Math.Round(cost, 2),
                jobList.Count(job =>
                    DateOnly.FromDateTime(job.QueuedAt.UtcDateTime) == date)));
        }

        return result;
    }
}
