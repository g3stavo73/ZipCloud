using System.Globalization;
using System.Text.Json;

namespace ZipCloud.Control;

public sealed record AvanTRunResult(
    bool Succeeded,
    string? ResultJson,
    decimal Cost,
    string? Error);

public interface IAvanTRunner
{
    Task<AvanTRunResult> RunAsync(
        Job job,
        Allocation allocation,
        CancellationToken cancellationToken);
}

/// <summary>
/// Runs the AvanT CLI as a child process. It never uses a shell, never passes
/// provider credentials, and accepts only the bounded cpu-matmul workload.
/// </summary>
public sealed class AvanTRunner(
    IConfiguration configuration,
    ILogger<AvanTRunner> logger) : IAvanTRunner
{
    private const string ExecutionSchema = "avant.execution/v1";

    public async Task<AvanTRunResult> RunAsync(
        Job job,
        Allocation allocation,
        CancellationToken cancellationToken)
    {
        var binary = configuration["AVANT_BIN"];
        if (string.IsNullOrWhiteSpace(binary))
        {
            binary = "avant";
        }

        var matrixSize = Math.Clamp(
            configuration.GetValue<int?>("ZIPCLOUD_AVANT_MATRIX_SIZE") ?? 128,
            2,
            2048);
        var logicalCores = Math.Max(1, Environment.ProcessorCount);
        var threads = Math.Clamp(
            configuration.GetValue<int?>("ZIPCLOUD_AVANT_THREADS") ?? Math.Min(logicalCores, 4),
            1,
            logicalCores);
        var timeout = TimeSpan.FromSeconds(Math.Clamp(
            configuration.GetValue<int?>("ZIPCLOUD_AVANT_TIMEOUT_SECONDS") ?? 300,
            1,
            3600));
        var workingSetMb = (3L * matrixSize * matrixSize * sizeof(ulong) + 1024 * 1024 - 1)
            / (1024 * 1024);
        var ramMb = Math.Max(64, workingSetMb + 16);

        AvanTProcessOutput output;
        try
        {
            output = await AvanTProcess.RunAsync(
                binary,
                [
                    "run",
                    "--workload", "cpu-matmul",
                    "--matrix-size", matrixSize.ToString(CultureInfo.InvariantCulture),
                    "--threads", threads.ToString(CultureInfo.InvariantCulture),
                    "--ram-mb", ramMb.ToString(CultureInfo.InvariantCulture),
                    "--json",
                ],
                timeout,
                cancellationToken);
        }
        catch (AvanTProcessException error)
        {
            logger.LogWarning(error, "AvanT execution failed to start or finish");
            return new AvanTRunResult(false, null, 0m, error.Message);
        }

        var stdout = output.Stdout;
        if (output.ExitCode != 0)
        {
            var detail = string.IsNullOrWhiteSpace(output.Stderr) ? stdout : output.Stderr;
            return new AvanTRunResult(
                false,
                null,
                0m,
                $"AvanT exited {output.ExitCode}: {Bounded(detail)}");
        }

        try
        {
            using var document = JsonDocument.Parse(stdout);
            var root = document.RootElement;
            var schema = root.GetProperty("schema").GetString();
            if (!string.Equals(schema, ExecutionSchema, StringComparison.Ordinal))
            {
                return new AvanTRunResult(
                    false,
                    null,
                    0m,
                    $"AvanT returned an unexpected schema: {schema ?? "(missing)"}");
            }
            if (!root.GetProperty("succeeded").GetBoolean())
            {
                return new AvanTRunResult(false, null, 0m, "AvanT reported an unsuccessful execution");
            }

            var wallMicroseconds = root.TryGetProperty("wall_time_us", out var wall)
                && wall.TryGetInt64(out var value)
                    ? value
                    : 0;
            var cost = allocation.HourlyRate *
                (decimal)wallMicroseconds / 3_600_000_000m;
            return new AvanTRunResult(
                true,
                stdout.Trim(),
                decimal.Round(cost, 6),
                null);
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            logger.LogWarning(error, "AvanT returned an unreadable execution report");
            return new AvanTRunResult(false, null, 0m, "AvanT returned an unreadable execution report");
        }
    }

    private static string Bounded(string value) =>
        value.Length <= 500 ? value.Trim() : value[..500].Trim();
}
