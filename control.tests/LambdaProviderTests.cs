using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Xunit;
using ZipCloud.Control;

namespace ZipCloud.Control.Tests;

public sealed class LambdaProviderTests
{
    private static readonly Profile Profile = Catalog.FindProfile("gpu-rtx4090")!;

    private static Allocation Allocation() =>
        new(
            "alloc-lambda",
            "tenant-test",
            Profile.Id,
            "lambda-test",
            AllocationStatus.Starting,
            "lambda",
            null,
            Profile.Region,
            Profile.Gpu,
            Profile.VramGb,
            Profile.Cpu,
            Profile.RamGb,
            Profile.StorageGb,
            Profile.HourlyRate,
            DateTimeOffset.UtcNow,
            null,
            null,
            null);

    [Fact]
    public async Task LaunchesAndTerminatesALambdaInstance()
    {
        var handler = new StubHandler((request, _) =>
            request.RequestUri!.AbsolutePath.EndsWith("/launch", StringComparison.Ordinal)
                ? Json("""{"data":{"instance_ids":["i-123"]}}""")
                : Json("""{"data":{"terminated_instances":[]}}"""));
        using var http = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://lambda.test/api/v1/"),
        };
        using var provider = new LambdaProvider(Configuration(), http);

        var result = await provider.ProvisionAsync(Profile, Allocation(), CancellationToken.None);

        Assert.Equal("i-123", result.InstanceId);
        var launch = Assert.Single(handler.Calls);
        Assert.Equal(HttpMethod.Post, launch.Method);
        Assert.Equal("/api/v1/instance-operations/launch", launch.Uri.AbsolutePath);
        Assert.Equal(
            "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("lambda-key:")),
            launch.Authorization);
        using var body = JsonDocument.Parse(launch.Body);
        Assert.Equal("us-west-1", body.RootElement.GetProperty("region_name").GetString());
        Assert.Equal(
            "gpu_1x_a100_sxm4",
            body.RootElement.GetProperty("instance_type_name").GetString());
        Assert.Equal("ssh-key", body.RootElement.GetProperty("ssh_key_names")[0].GetString());
        Assert.Equal("lambda-test", body.RootElement.GetProperty("name").GetString());

        await provider.StopAsync(
            Allocation() with { ProviderInstanceId = "i-123" },
            CancellationToken.None);

        var terminate = handler.Calls[1];
        Assert.Equal("/api/v1/instance-operations/terminate", terminate.Uri.AbsolutePath);
        using var terminateBody = JsonDocument.Parse(terminate.Body);
        Assert.Equal("i-123", terminateBody.RootElement.GetProperty("instance_ids")[0].GetString());
    }

    [Theory]
    [InlineData("active", ProviderInstanceState.Healthy)]
    [InlineData("booting", ProviderInstanceState.Healthy)]
    [InlineData("unhealthy", ProviderInstanceState.Lost)]
    [InlineData("preempted", ProviderInstanceState.Lost)]
    [InlineData("terminated", ProviderInstanceState.Lost)]
    [InlineData("terminating", ProviderInstanceState.Lost)]
    [InlineData("something-new", ProviderInstanceState.Unknown)]
    public async Task MapsLambdaInstanceStatus(string status, ProviderInstanceState expected)
    {
        var handler = new StubHandler((_, _) =>
            Json("{\"data\":{\"status\":\"" + status + "\"}}"));
        using var http = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://lambda.test/api/v1/"),
        };
        using var provider = new LambdaProvider(Configuration(), http);

        var actual = await provider.CheckInstanceAsync(
            Allocation() with { ProviderInstanceId = "i-123" },
            CancellationToken.None);

        Assert.Equal(expected, actual);
    }

    [Fact]
    public async Task TreatsAMissingLambdaInstanceAsLost()
    {
        var handler = new StubHandler((_, _) => new HttpResponseMessage(HttpStatusCode.NotFound));
        using var http = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://lambda.test/api/v1/"),
        };
        using var provider = new LambdaProvider(Configuration(), http);

        var actual = await provider.CheckInstanceAsync(
            Allocation() with { ProviderInstanceId = "i-gone" },
            CancellationToken.None);

        Assert.Equal(ProviderInstanceState.Lost, actual);
    }

    private static IConfiguration Configuration() =>
        new ConfigurationManager
        {
            ["LAMBDA_API_KEY"] = "lambda-key",
            ["LAMBDA_SSH_KEY"] = "ssh-key",
            ["LAMBDA_REGION"] = "us-west-1",
            ["LAMBDA_INSTANCE_GPU_RTX4090"] = "gpu_1x_a100_sxm4",
        };

    private static HttpResponseMessage Json(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

    private sealed class StubHandler(
        Func<HttpRequestMessage, string, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<Call> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken);
            Calls.Add(new Call(
                request.Method,
                request.RequestUri!,
                body,
                request.Headers.Authorization?.ToString()));
            return respond(request, body);
        }
    }

    private sealed record Call(
        HttpMethod Method,
        Uri Uri,
        string Body,
        string? Authorization);
}
