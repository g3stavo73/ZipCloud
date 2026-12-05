using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ZipCloud.Control;

namespace ZipCloud.Control.Tests;

public sealed class AvanTComputeProbeTests
{
    [Fact]
    public async Task ParsesTheFabricContract()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var script = await WriteScript(
            """
            #!/bin/sh
            cat <<'JSON'
            {
              "schema": "avant.fabric/v1",
              "generated_at": "2026-12-05T18:00:00Z",
              "host": { "os": "linux", "architecture": "x86_64" },
              "cpu": {
                "logical_cores": 8,
                "host_memory": { "total_bytes": 34359738368, "available_bytes": 17179869184 }
              },
              "compute_pools": [
                {
                  "id": "cpu-ai",
                  "kind": "ai-compute",
                  "unit": "worker-thread",
                  "backend": "cpu-matmul",
                  "source": "physical",
                  "physical_source": "cpu",
                  "total_units": 8,
                  "available_units": 8,
                  "available": true,
                  "workloads": ["cpu-matmul"],
                  "framework_adapters": ["native-cli"],
                  "detail": "Logical CPU pool."
                }
              ],
              "memory_pools": [
                {
                  "id": "host-ai-memory",
                  "domain": "host_ram",
                  "source": "physical",
                  "total_bytes": 34359738368,
                  "available_bytes": 17179869184,
                  "available": true,
                  "virtualized": false,
                  "detail": "Host-backed memory, not VRAM."
                }
              ],
              "framework_adapters": [
                { "id": "native-cli", "status": "implemented", "detail": "CLI." }
              ],
              "capabilities": {
                "workloads": ["cpu-matmul"],
                "distributed_execution": false,
                "reservations": false,
                "cancellation": false,
                "telemetry": "process-local"
              },
              "limitations": ["Logical pools do not add physical capacity."]
            }
            JSON
            """);

        try
        {
            var probe = CreateProbe(script);
            var fabric = await probe.GetFabricAsync(CancellationToken.None);

            Assert.Equal("avant.fabric/v1", fabric.Schema);
            Assert.Equal(8, fabric.LogicalCores);
            Assert.Single(fabric.ComputePools);
            Assert.Equal("cpu-ai", fabric.ComputePools[0].Id);
            Assert.Equal("host_ram", fabric.MemoryPools[0].Domain);
            Assert.False(fabric.DistributedExecution);
        }
        finally
        {
            File.Delete(script);
        }
    }

    [Fact]
    public async Task ParsesAnInfeasiblePlanAndAcceptsExitCodeTwo()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var script = await WriteScript(
            """
            #!/bin/sh
            cat <<'JSON'
            {
              "schema": "avant.plan/v1",
              "feasible": false,
              "reasons": ["GPU execution is not implemented."],
              "warnings": ["No reservation is created."]
            }
            JSON
            exit 2
            """);

        try
        {
            var probe = CreateProbe(script);
            var plan = await probe.PlanAsync(
                new AvanTPlanQuery("cpu-matmul", "native-cli", 2, 512, 1, 1024),
                CancellationToken.None);

            Assert.False(plan.Feasible);
            Assert.Contains("GPU", plan.Reasons[0], StringComparison.Ordinal);
            Assert.False(string.IsNullOrWhiteSpace(plan.Json));
        }
        finally
        {
            File.Delete(script);
        }
    }

    [Fact]
    public async Task RejectsAnUnexpectedFabricSchema()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var script = await WriteScript(
            """
            #!/bin/sh
            cat <<'JSON'
            { "schema": "avant.fabric/v2" }
            JSON
            """);

        try
        {
            var probe = CreateProbe(script);
            await Assert.ThrowsAsync<AvanTProbeException>(
                () => probe.GetFabricAsync(CancellationToken.None));
        }
        finally
        {
            File.Delete(script);
        }
    }

    [Fact]
    public async Task ReportsAMissingBinaryWithoutInventingCapacity()
    {
        var probe = CreateProbe("/definitely/not/an/avant-binary");

        var error = await Assert.ThrowsAsync<AvanTProbeException>(
            () => probe.GetFabricAsync(CancellationToken.None));

        Assert.Contains("AVANT_BIN", error.Message, StringComparison.Ordinal);
    }

    private static AvanTComputeProbe CreateProbe(string binary)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AVANT_BIN"] = binary,
            })
            .Build();
        return new AvanTComputeProbe(
            configuration,
            NullLogger<AvanTComputeProbe>.Instance);
    }

    private static async Task<string> WriteScript(string content)
    {
        var script = Path.Combine(
            Path.GetTempPath(),
            $"fake-avant-{Guid.NewGuid():N}.sh");
        await File.WriteAllTextAsync(script, content);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(
                script,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        return script;
    }
}
