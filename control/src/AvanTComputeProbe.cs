using System.Globalization;
using System.Text.Json;

namespace ZipCloud.Control;

public sealed class AvanTProbeException : Exception
{
    public AvanTProbeException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

public interface IAvanTComputeProbe
{
    Task<AvanTFabric> GetFabricAsync(CancellationToken cancellationToken);

    Task<AvanTPlan> PlanAsync(
        AvanTPlanQuery query,
        CancellationToken cancellationToken);
}

/// <summary>
/// Reads AvanT's versioned fabric and plan contracts. It never invents
/// capacity when AvanT is missing or returns an invalid contract.
/// </summary>
public sealed class AvanTComputeProbe(
    IConfiguration configuration,
    ILogger<AvanTComputeProbe> logger) : IAvanTComputeProbe
{
    private const string FabricSchema = "avant.fabric/v1";
    private const string PlanSchema = "avant.plan/v1";

    public async Task<AvanTFabric> GetFabricAsync(CancellationToken cancellationToken)
    {
        var output = await RunAsync(["fabric", "--json"], cancellationToken);
        if (output.ExitCode != 0)
        {
            throw new AvanTProbeException(
                $"AvanT fabric exited {output.ExitCode}: {Bounded(output.Stderr)}");
        }

        try
        {
            using var document = JsonDocument.Parse(output.Stdout);
            var root = document.RootElement;
            var schema = RequiredString(root, "schema");
            if (!string.Equals(schema, FabricSchema, StringComparison.Ordinal))
            {
                throw new AvanTProbeException(
                    $"AvanT returned an unexpected fabric schema: {schema}");
            }

            var cpu = RequiredProperty(root, "cpu");
            var hostMemory = RequiredProperty(cpu, "host_memory");
            var computePools = RequiredArray(root, "compute_pools")
                .Select(ReadComputePool)
                .ToArray();
            var memoryPools = RequiredArray(root, "memory_pools")
                .Select(ReadMemoryPool)
                .ToArray();
            var adapters = RequiredArray(root, "framework_adapters")
                .Select(ReadFrameworkAdapter)
                .ToArray();
            var capabilities = RequiredProperty(root, "capabilities");

            return new AvanTFabric(
                schema,
                RequiredTimestamp(root, "generated_at"),
                RequiredInt64(cpu, "logical_cores"),
                RequiredInt64(hostMemory, "total_bytes"),
                RequiredInt64(hostMemory, "available_bytes"),
                computePools,
                memoryPools,
                adapters,
                RequiredStrings(capabilities, "workloads"),
                RequiredBool(capabilities, "distributed_execution"),
                RequiredBool(capabilities, "reservations"),
                RequiredBool(capabilities, "cancellation"),
                RequiredString(capabilities, "telemetry"),
                RequiredStrings(root, "limitations"));
        }
        catch (JsonException error)
        {
            logger.LogWarning(error, "AvanT returned unreadable fabric JSON");
            throw new AvanTProbeException("AvanT returned unreadable fabric JSON", error);
        }
        catch (KeyNotFoundException error)
        {
            logger.LogWarning(error, "AvanT fabric contract is missing a required field");
            throw new AvanTProbeException(
                "AvanT fabric contract is missing a required field",
                error);
        }
    }

    public async Task<AvanTPlan> PlanAsync(
        AvanTPlanQuery query,
        CancellationToken cancellationToken)
    {
        var output = await RunAsync(
            [
                "plan",
                "--workload", query.Workload,
                "--framework", query.Framework,
                "--cpu-cores", query.CpuCores.ToString(CultureInfo.InvariantCulture),
                "--ram-mb", query.RamMb.ToString(CultureInfo.InvariantCulture),
                "--gpu-count", query.GpuCount.ToString(CultureInfo.InvariantCulture),
                "--vram-mb", query.VramMb.ToString(CultureInfo.InvariantCulture),
                "--json",
            ],
            cancellationToken);

        if (output.ExitCode is not (0 or 2))
        {
            throw new AvanTProbeException(
                $"AvanT plan exited {output.ExitCode}: {Bounded(output.Stderr)}");
        }

        try
        {
            using var document = JsonDocument.Parse(output.Stdout);
            var root = document.RootElement;
            var schema = RequiredString(root, "schema");
            if (!string.Equals(schema, PlanSchema, StringComparison.Ordinal))
            {
                throw new AvanTProbeException(
                    $"AvanT returned an unexpected plan schema: {schema}");
            }

            return new AvanTPlan(
                schema,
                RequiredBool(root, "feasible"),
                RequiredStrings(root, "reasons"),
                RequiredStrings(root, "warnings"),
                output.Stdout.Trim());
        }
        catch (JsonException error)
        {
            logger.LogWarning(error, "AvanT returned unreadable plan JSON");
            throw new AvanTProbeException("AvanT returned unreadable plan JSON", error);
        }
        catch (KeyNotFoundException error)
        {
            logger.LogWarning(error, "AvanT plan contract is missing a required field");
            throw new AvanTProbeException(
                "AvanT plan contract is missing a required field",
                error);
        }
    }

    private async Task<AvanTProcessOutput> RunAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        var binary = configuration["AVANT_BIN"];
        if (string.IsNullOrWhiteSpace(binary))
        {
            binary = "avant";
        }

        var timeout = TimeSpan.FromSeconds(Math.Clamp(
            configuration.GetValue<int?>("ZIPCLOUD_AVANT_PROBE_TIMEOUT_SECONDS") ?? 15,
            1,
            300));
        try
        {
            return await AvanTProcess.RunAsync(binary, arguments, timeout, cancellationToken);
        }
        catch (AvanTProcessException error)
        {
            logger.LogWarning(error, "AvanT probe failed");
            throw new AvanTProbeException(error.Message, error);
        }
    }

    private static AvanTComputePool ReadComputePool(JsonElement element) =>
        new(
            RequiredString(element, "id"),
            RequiredString(element, "kind"),
            RequiredString(element, "unit"),
            RequiredString(element, "backend"),
            RequiredString(element, "source"),
            RequiredString(element, "physical_source"),
            RequiredInt64(element, "total_units"),
            RequiredInt64(element, "available_units"),
            RequiredBool(element, "available"),
            RequiredStrings(element, "workloads"),
            RequiredStrings(element, "framework_adapters"),
            RequiredString(element, "detail"));

    private static AvanTMemoryPool ReadMemoryPool(JsonElement element) =>
        new(
            RequiredString(element, "id"),
            RequiredString(element, "domain"),
            RequiredString(element, "source"),
            RequiredInt64(element, "total_bytes"),
            RequiredInt64(element, "available_bytes"),
            RequiredBool(element, "available"),
            RequiredBool(element, "virtualized"),
            RequiredString(element, "detail"));

    private static AvanTFrameworkAdapter ReadFrameworkAdapter(JsonElement element) =>
        new(
            RequiredString(element, "id"),
            RequiredString(element, "status"),
            RequiredString(element, "detail"));

    private static JsonElement RequiredProperty(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            throw new KeyNotFoundException($"missing required field: {name}");
        }
        return value;
    }

    private static string RequiredString(JsonElement element, string name)
    {
        var value = RequiredProperty(element, name);
        return value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : throw new KeyNotFoundException($"field is not a string: {name}");
    }

    private static long RequiredInt64(JsonElement element, string name)
    {
        var value = RequiredProperty(element, name);
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number)
            ? number
            : throw new KeyNotFoundException($"field is not an integer: {name}");
    }

    private static bool RequiredBool(JsonElement element, string name)
    {
        var value = RequiredProperty(element, name);
        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new KeyNotFoundException($"field is not a boolean: {name}"),
        };
    }

    private static IReadOnlyList<string> RequiredStrings(JsonElement element, string name)
    {
        var value = RequiredProperty(element, name);
        if (value.ValueKind != JsonValueKind.Array)
        {
            throw new KeyNotFoundException($"field is not an array: {name}");
        }
        return value.EnumerateArray()
            .Select(item => item.ValueKind == JsonValueKind.String
                ? item.GetString() ?? string.Empty
                : throw new KeyNotFoundException($"array item is not a string: {name}"))
            .ToArray();
    }

    private static JsonElement.ArrayEnumerator RequiredArray(JsonElement element, string name)
    {
        var value = RequiredProperty(element, name);
        return value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray()
            : throw new KeyNotFoundException($"field is not an array: {name}");
    }

    private static DateTimeOffset RequiredTimestamp(JsonElement element, string name)
    {
        var text = RequiredString(element, name);
        return DateTimeOffset.TryParse(
            text,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var value)
            ? value
            : throw new KeyNotFoundException($"field is not a timestamp: {name}");
    }

    private static string Bounded(string value) =>
        value.Length <= 500 ? value.Trim() : value[..500].Trim();
}
