using System.Net;
using System.Text;
using System.Text.Json;
using Xunit;
using ZipCloud.Client;

namespace ZipCloud.Client.Tests;

public sealed class ZipCloudApiClientTests
{
    private const string UserJson = """
        {"id":"user-1","email":"operator@example.com","name":"Operator","provider":"development","tenantId":"default"}
        """;

    [Fact]
    public async Task DevLoginStoresTheJwtAndSendsItOnProtectedCalls()
    {
        var handler = new StubHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/auth/dev-login"))
            {
                return Json(SessionJson("jwt-1"));
            }

            return Json("[]");
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://control.test/") };
        using var client = new ZipCloudApiClient("http://control.test", http);

        var session = await client.DevLoginAsync("operator@example.com", "Operator");
        var allocations = await client.GetAllocationsAsync();

        Assert.Equal("jwt-1", session.AccessToken);
        Assert.Equal("operator@example.com", client.User?.Email);
        Assert.Empty(allocations);
        Assert.Equal("Bearer jwt-1", handler.Calls[1].Authorization);
    }

    [Fact]
    public async Task RefreshesAnExpiredJwtAndRetriesTheRequest()
    {
        var machinesCalls = 0;
        var handler = new StubHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/auth/dev-login"))
            {
                return Json(SessionJson("jwt-1"));
            }

            if (request.RequestUri!.AbsolutePath.EndsWith("/auth/refresh"))
            {
                return Json(SessionJson("jwt-2"));
            }

            if (!request.RequestUri!.AbsolutePath.EndsWith("/machines"))
            {
                return Json("[]");
            }

            machinesCalls++;
            return machinesCalls == 1
                ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
                : Json("[]");
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://control.test/") };
        using var client = new ZipCloudApiClient("http://control.test", http);
        await client.DevLoginAsync("operator@example.com", "Operator");
        handler.Calls.Clear();
        machinesCalls = 0;

        var allocations = await client.GetAllocationsAsync();

        Assert.Empty(allocations);
        Assert.Equal(3, handler.Calls.Count);
        Assert.Equal("Bearer jwt-1", handler.Calls[0].Authorization);
        Assert.EndsWith("/auth/refresh", handler.Calls[1].Path);
        Assert.Equal("Bearer jwt-2", handler.Calls[2].Authorization);
    }

    [Fact]
    public async Task SendsTheServiceApiKeyOnEveryRequest()
    {
        var handler = new StubHandler(_ => Json(UserJson));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://control.test/") };
        using var client = new ZipCloudApiClient("http://control.test", http);

        client.SetApiKey("service-key");
        await client.ValidateApiKeyAsync();

        Assert.Equal("service-key", handler.Calls[0].ApiKey);
        Assert.Equal("operator@example.com", client.User?.Email);
    }

    [Fact]
    public async Task SurfacesTheControlPlaneErrorBody()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent(
                """{"error":"unknown profile: nope"}""",
                Encoding.UTF8,
                "application/json"),
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://control.test/") };
        using var client = new ZipCloudApiClient("http://control.test", http);
        client.SetApiKey("service-key");

        var error = await Assert.ThrowsAsync<ZipCloudApiException>(
            () => client.StartMachineAsync("nope"));

        Assert.Equal(400, error.StatusCode);
        Assert.Contains("unknown profile", error.Message);
    }

    [Fact]
    public void NormalizesTheBaseAddress()
    {
        using var http = new HttpClient(new StubHandler(_ => Json("[]")));
        using var client = new ZipCloudApiClient("http://control.test:5080/", http);

        Assert.Equal("http://control.test:5080", client.BaseUrl);

        client.SetBaseAddress("https://zipcloud.example");
        Assert.Equal("https://zipcloud.example", client.BaseUrl);
    }

    private static string SessionJson(string token) =>
        "{\"accessToken\":\"" + token + "\",\"expiresIn\":3600,\"user\":" + UserJson + "}";

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
        : HttpMessageHandler
    {
        public List<Call> Calls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Calls.Add(new Call(
                request.RequestUri!.AbsolutePath,
                request.Headers.Authorization?.ToString(),
                request.Headers.TryGetValues("X-API-Key", out var values)
                    ? values.FirstOrDefault()
                    : null));
            return Task.FromResult(respond(request));
        }
    }

    private sealed record Call(string Path, string? Authorization, string? ApiKey);
}
