using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ZipCloud.Control;

public sealed record ProviderProvisionResult(string InstanceId, string Status);

public interface IMachineProvider
{
    string Name { get; }

    bool IsConfigured { get; }

    Task<bool> CheckHealthAsync(CancellationToken cancellationToken);

    Task<ProviderProvisionResult> ProvisionAsync(
        Profile profile,
        Allocation allocation,
        CancellationToken cancellationToken);

    Task StopAsync(Allocation allocation, CancellationToken cancellationToken);
}

/// <summary>
/// Development adapter. It records an allocation and returns a synthetic instance id;
/// it does not rent or contact a cloud provider.
/// </summary>
public sealed class LocalDevelopmentProvider(string name = "local") : IMachineProvider
{
    public string Name => name;

    public bool IsConfigured => true;

    public Task<bool> CheckHealthAsync(CancellationToken cancellationToken) =>
        Task.FromResult(true);

    public Task<ProviderProvisionResult> ProvisionAsync(
        Profile profile,
        Allocation allocation,
        CancellationToken cancellationToken) =>
        Task.FromResult(new ProviderProvisionResult($"local-{allocation.Id}", AllocationStatus.Running));

    public Task StopAsync(Allocation allocation, CancellationToken cancellationToken) =>
        Task.CompletedTask;
}

/// <summary>
/// RunPod REST adapter. Configure RUNPOD_API_KEY to enable it. GPU ids can be
/// overridden per profile with RUNPOD_GPU_&lt;PROFILE_ID&gt;; otherwise the
/// profile gpu name is used as a best-effort RunPod gpuTypeId.
/// </summary>
public sealed class RunPodProvider : IMachineProvider, IDisposable
{
    private const string DefaultBaseUrl = "https://rest.runpod.io/v1/";
    private readonly HttpClient _http;
    private readonly string? _apiKey;

    public RunPodProvider(IConfiguration configuration)
    {
        _apiKey = configuration["RUNPOD_API_KEY"];
        var baseUrl = configuration["RUNPOD_BASE_URL"] ?? DefaultBaseUrl;
        _http = new HttpClient
        {
            BaseAddress = new Uri(baseUrl),
            Timeout = TimeSpan.FromSeconds(20),
        };
        if (!string.IsNullOrWhiteSpace(_apiKey))
        {
            _http.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", _apiKey);
        }
    }

    public string Name => "runpod";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_apiKey);

    public async Task<bool> CheckHealthAsync(CancellationToken cancellationToken)
    {
        if (!IsConfigured)
        {
            return false;
        }

        using var response = await _http.GetAsync("pods?limit=1", cancellationToken);
        return response.IsSuccessStatusCode;
    }

    public async Task<ProviderProvisionResult> ProvisionAsync(
        Profile profile,
        Allocation allocation,
        CancellationToken cancellationToken)
    {
        if (!IsConfigured)
        {
            throw new InvalidOperationException("RUNPOD_API_KEY is not configured");
        }

        var gpuTypeId = Environment.GetEnvironmentVariable(
            $"RUNPOD_GPU_{profile.Id.Replace('-', '_').ToUpperInvariant()}");
        var request = new RunPodCreatePodRequest(
            allocation.Name,
            Environment.GetEnvironmentVariable("RUNPOD_IMAGE") ??
                "runpod/pytorch:2.4.0-py3.11-cuda12.4.1-devel-ubuntu22.04",
            [string.IsNullOrWhiteSpace(gpuTypeId) ? profile.Gpu : gpuTypeId],
            1,
            Math.Max(1, profile.StorageGb / 100),
            Math.Max(1, profile.StorageGb),
            "8888/http,22/tcp");

        using var response = await _http.PostAsJsonAsync("pods", request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(
                $"RunPod returned {(int)response.StatusCode}: {Trim(body)}");
        }

        using var json = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(cancellationToken));
        var id = json.RootElement.TryGetProperty("id", out var idProperty)
            ? idProperty.GetString()
            : null;
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new HttpRequestException("RunPod response did not include a pod id");
        }

        return new ProviderProvisionResult(id, AllocationStatus.Running);
    }

    public async Task StopAsync(Allocation allocation, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(allocation.ProviderInstanceId))
        {
            return;
        }

        using var response = await _http.DeleteAsync(
            $"pods/{Uri.EscapeDataString(allocation.ProviderInstanceId)}",
            cancellationToken);
        if (!response.IsSuccessStatusCode &&
            response.StatusCode != System.Net.HttpStatusCode.NotFound)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(
                $"RunPod returned {(int)response.StatusCode}: {Trim(body)}");
        }
    }

    public void Dispose() => _http.Dispose();

    private static string Trim(string value) => value.Length <= 300 ? value : value[..300];

    private sealed record RunPodCreatePodRequest(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("imageName")] string ImageName,
        [property: JsonPropertyName("gpuTypeIds")] string[] GpuTypeIds,
        [property: JsonPropertyName("gpuCount")] int GpuCount,
        [property: JsonPropertyName("volumeInGb")] int VolumeInGb,
        [property: JsonPropertyName("containerDiskInGb")] int ContainerDiskInGb,
        [property: JsonPropertyName("ports")] string Ports);
}

public static class ProviderFactory
{
    public static IReadOnlyList<IMachineProvider> Create(IConfiguration configuration)
    {
        var names = (configuration["ZIPCLOUD_PROVIDERS"] ?? "local")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(name => name.ToLowerInvariant())
            .Distinct()
            .ToArray();

        var providers = new List<IMachineProvider>();
        foreach (var name in names)
        {
            providers.Add(name switch
            {
                "local" or "local-development" => new LocalDevelopmentProvider("local"),
                "runpod" => new RunPodProvider(configuration),
                _ => throw new InvalidOperationException(
                    $"Unknown ZIPCLOUD_PROVIDERS entry '{name}'. Supported values: local, runpod."),
            });
        }

        return providers;
    }
}
