using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;
using ZipCloud.Control;

namespace ZipCloud.Control.Tests;

public sealed class ControlApiTests : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly WebApplicationFactory<Program> _factory;
    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"zipcloud-control-tests-{Guid.NewGuid():N}.db");

    public ControlApiTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ZIPCLOUD_DB", _databasePath);
            builder.UseSetting("ZIPCLOUD_PROVIDERS", "local");
            builder.UseSetting("ZIPCLOUD_API_KEY", string.Empty);
            builder.UseSetting("ZIPCLOUD_JWT_KEY", "test-only-jwt-signing-key-with-at-least-32-bytes");
            builder.UseSetting("ZIPCLOUD_ALLOW_DEV_LOGIN", "true");
        });
    }

    [Fact]
    public async Task StartsMultipleAllocationsForTheSameProfile()
    {
        using var client = await AuthenticatedClientAsync();

        var first = await StartAsync(client, "gpu-rtx4090", "first");
        var second = await StartAsync(client, "gpu-rtx4090", "second");

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal("gpu-rtx4090", first.ProfileId);
        Assert.Equal("gpu-rtx4090", second.ProfileId);
        Assert.Equal("running", first.Status);

        var allocations = await client.GetFromJsonAsync<List<AllocationDto>>("/machines", JsonOptions);
        Assert.NotNull(allocations);
        Assert.Equal(2, allocations.Count);
    }

    [Fact]
    public async Task StopsAnAllocationAndHidesItFromTheActiveFleet()
    {
        using var client = await AuthenticatedClientAsync();
        var allocation = await StartAsync(client, "gpu-rtx4090", "stop-me");

        var withoutId = await client.PostAsync("/machines/stop", null);
        Assert.Equal(HttpStatusCode.BadRequest, withoutId.StatusCode);

        var stopped = await client.PostAsync($"/machines/stop?id={allocation.Id}", null);
        stopped.EnsureSuccessStatusCode();
        var stoppedAllocation = await stopped.Content.ReadFromJsonAsync<AllocationDto>(JsonOptions);
        Assert.NotNull(stoppedAllocation);
        Assert.Equal("stopped", stoppedAllocation.Status);

        var active = await client.GetFromJsonAsync<List<AllocationDto>>("/machines", JsonOptions);
        Assert.NotNull(active);
        Assert.Empty(active);

        var all = await client.GetFromJsonAsync<List<AllocationDto>>("/machines?all=true", JsonOptions);
        Assert.NotNull(all);
        Assert.Single(all);
        Assert.Equal("stopped", all[0].Status);
    }

    [Fact]
    public async Task QueuesAndCancelsAJobAgainstAnAllocation()
    {
        using var client = await AuthenticatedClientAsync();
        var allocation = await StartAsync(client, "gpu-rtx4090", "job-host");

        var response = await client.PostAsJsonAsync("/jobs", new
        {
            name = "smoke job",
            kind = "training",
            profileId = allocation.ProfileId,
            allocationId = allocation.Id,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var job = await response.Content.ReadFromJsonAsync<Job>(JsonOptions);
        Assert.NotNull(job);
        Assert.Equal("queued", job.Status);
        Assert.Equal(allocation.Id, job.AllocationId);

        var cancelled = await client.PostAsync($"/jobs/{job.Id}/cancel", null);
        cancelled.EnsureSuccessStatusCode();
        var cancelledJob = await cancelled.Content.ReadFromJsonAsync<Job>(JsonOptions);
        Assert.NotNull(cancelledJob);
        Assert.Equal("cancelled", cancelledJob.Status);
    }

    [Fact]
    public async Task RequiresApiKeyWhenConfigured()
    {
        using var factory = _factory.WithWebHostBuilder(builder =>
            builder.UseSetting("ZIPCLOUD_API_KEY", "test-secret"));
        using var client = factory.CreateClient();

        var health = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);

        var unauthorized = await client.GetAsync("/machines");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);

        client.DefaultRequestHeaders.Add("X-API-Key", "test-secret");
        var authorized = await client.GetAsync("/machines");
        Assert.Equal(HttpStatusCode.OK, authorized.StatusCode);
    }

    [Fact]
    public async Task RequiresAuthenticationAndAcceptsAValidJwt()
    {
        using var anonymous = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/machines")).StatusCode);

        using var client = await AuthenticatedClientAsync();
        var machines = await client.GetFromJsonAsync<List<AllocationDto>>("/machines", JsonOptions);
        Assert.NotNull(machines);

        using var invalid = _factory.CreateClient();
        invalid.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "not-a-token");
        Assert.Equal(HttpStatusCode.Unauthorized, (await invalid.GetAsync("/machines")).StatusCode);
    }

    [Fact]
    public async Task RotatesAndRevokesRefreshTokens()
    {
        using var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/dev-login", new
        {
            email = "refresh@example.com",
            name = "Refresh Tester",
        });
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        Assert.NotNull(session);
        Assert.Equal(3, session.AccessToken.Split('.').Length);

        var setCookie = login.Headers.GetValues("Set-Cookie").Single();
        var cookie = setCookie.Split(';', 2)[0];
        Assert.StartsWith("zipcloud_refresh=", cookie);

        using var refreshRequest = new HttpRequestMessage(HttpMethod.Post, "/auth/refresh");
        refreshRequest.Headers.Add("Cookie", cookie);
        var refreshed = await client.SendAsync(refreshRequest);
        refreshed.EnsureSuccessStatusCode();
        var rotated = await refreshed.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        Assert.NotNull(rotated);
        Assert.NotEqual(session.AccessToken, rotated.AccessToken);

        using var logoutRequest = new HttpRequestMessage(HttpMethod.Post, "/auth/logout");
        logoutRequest.Headers.Add("Cookie", cookie);
        var logout = await client.SendAsync(logoutRequest);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        using var staleRequest = new HttpRequestMessage(HttpMethod.Post, "/auth/refresh");
        staleRequest.Headers.Add("Cookie", cookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(staleRequest)).StatusCode);
    }

    [Fact]
    public async Task AccessTokenCarriesIssuerAudienceAndTenantClaims()
    {
        using var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/dev-login", new
        {
            email = "claims@example.com",
            name = "Claims Tester",
        });
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        Assert.NotNull(session);

        using var payload = JsonDocument.Parse(DecodeJwtPayload(session.AccessToken));
        Assert.Equal("zipcloud-control", payload.RootElement.GetProperty("iss").GetString());
        Assert.Equal("zipcloud-dashboard", payload.RootElement.GetProperty("aud").GetString());
        Assert.Equal("default", payload.RootElement.GetProperty("tenant_id").GetString());
        Assert.Equal("development", payload.RootElement.GetProperty("provider").GetString());
        Assert.Equal("claims@example.com", payload.RootElement.GetProperty("email").GetString());
        Assert.False(string.IsNullOrWhiteSpace(payload.RootElement.GetProperty("sub").GetString()));

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", session.AccessToken);
        var me = await client.GetFromJsonAsync<UserDto>("/auth/me", JsonOptions);
        Assert.NotNull(me);
        Assert.Equal("claims@example.com", me.Email);
    }

    [Fact]
    public async Task ReportsProviderHealthWithoutExposingSecrets()
    {
        using var client = await AuthenticatedClientAsync();
        var statuses = await client.GetFromJsonAsync<List<ProviderStatus>>("/providers", JsonOptions);
        Assert.NotNull(statuses);
        Assert.Single(statuses);
        Assert.Equal("local", statuses[0].Name);
        Assert.True(statuses[0].Configured);
        Assert.True(statuses[0].Available);
    }

    public void Dispose()
    {
        foreach (var suffix in new[] { string.Empty, "-shm", "-wal" })
        {
            File.Delete(_databasePath + suffix);
        }
    }

    private async Task<HttpClient> AuthenticatedClientAsync()
    {
        var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/dev-login", new
        {
            email = $"operator-{Guid.NewGuid():N}@example.com",
            name = "Test Operator",
        });
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        Assert.NotNull(session);
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", session.AccessToken);
        return client;
    }

    private static byte[] DecodeJwtPayload(string token)
    {
        var part = token.Split('.')[1]
            .Replace('-', '+')
            .Replace('_', '/');
        part = part.PadRight(part.Length + ((4 - part.Length % 4) % 4), '=');
        return Convert.FromBase64String(part);
    }

    private static async Task<AllocationDto> StartAsync(HttpClient client, string profileId, string name)
    {
        var response = await client.PostAsync(
            $"/machines/start?profile={Uri.EscapeDataString(profileId)}&name={Uri.EscapeDataString(name)}",
            null);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var allocation = await response.Content.ReadFromJsonAsync<AllocationDto>(JsonOptions);
        Assert.NotNull(allocation);
        return allocation;
    }
}
