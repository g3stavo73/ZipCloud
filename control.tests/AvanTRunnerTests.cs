using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ZipCloud.Control;

namespace ZipCloud.Control.Tests;

public sealed class AvanTRunnerTests
{
    [Fact]
    public async Task ReportsAMissingAvanTBinaryWithoutThrowing()
    {
        var runner = CreateRunner("/definitely/not/an/avant-binary");
        var result = await runner.RunAsync(
            Job(),
            Allocation(),
            CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains("AVANT_BIN", result.Error);
        Assert.Null(result.ResultJson);
    }

    [Fact]
    public async Task ParsesAValidExecutionReportAndCalculatesCost()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var script = Path.Combine(Path.GetTempPath(), $"fake-avant-{Guid.NewGuid():N}.sh");
        await File.WriteAllTextAsync(
            script,
            """
            #!/bin/sh
            cat <<'JSON'
            {
              "schema": "avant.execution/v1",
              "succeeded": true,
              "wall_time_us": 3600000000
            }
            JSON
            """);
        File.SetUnixFileMode(
            script,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        try
        {
            var runner = CreateRunner(script);
            var result = await runner.RunAsync(
                Job(),
                Allocation(),
                CancellationToken.None);

            Assert.True(result.Succeeded);
            Assert.NotNull(result.ResultJson);
            Assert.Equal(2m, result.Cost);
            Assert.Null(result.Error);
        }
        finally
        {
            File.Delete(script);
        }
    }

    private static AvanTRunner CreateRunner(string binary)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AVANT_BIN"] = binary,
            })
            .Build();
        return new AvanTRunner(configuration, NullLogger<AvanTRunner>.Instance);
    }

    private static Job Job() =>
        new(
            "job-1",
            "default",
            "job-1",
            "training",
            "gpu-rtx4090",
            "alloc-1",
            JobStatus.Running,
            5,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow,
            null,
            0,
            null);

    private static Allocation Allocation() =>
        new(
            "alloc-1",
            "default",
            "gpu-rtx4090",
            "alloc-1",
            AllocationStatus.Running,
            "local",
            null,
            "eu-west-1",
            "RTX 4090",
            24,
            "16 vCPU",
            64,
            1024,
            2m,
            DateTimeOffset.UtcNow.AddMinutes(-5),
            DateTimeOffset.UtcNow.AddMinutes(-5),
            null,
            null);
}
