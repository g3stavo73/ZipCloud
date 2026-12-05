using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace ZipCloud.Client;

public sealed class ZipCloudApiException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

public sealed class ZipCloudApiClient : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly bool _ownsHttpClient;
    private string _baseAddress;
    private string? _accessToken;
    private string? _apiKey;

    public ZipCloudApiClient(string baseUrl, HttpClient? httpClient = null)
    {
        _ownsHttpClient = httpClient is null;
        _http = httpClient ?? CreateHttpClient();
        _baseAddress = NormalizeBaseAddress(baseUrl);
    }

    public string BaseUrl => _baseAddress;

    public User? User { get; private set; }

    public bool IsAuthenticated => _accessToken is not null || _apiKey is not null;

    public static HttpClient CreateHttpClient() =>
        new(new HttpClientHandler
        {
            UseCookies = true,
            CookieContainer = new CookieContainer(),
        })
        {
            Timeout = TimeSpan.FromSeconds(30),
        };

    public void SetBaseAddress(string baseUrl) =>
        _baseAddress = NormalizeBaseAddress(baseUrl);

    public void SetApiKey(string? apiKey) =>
        _apiKey = string.IsNullOrWhiteSpace(apiKey) ? null : apiKey.Trim();

    public async Task<HealthResponse> GetHealthAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.GetAsync(Url("health"), cancellationToken);
        return await ReadAsync<HealthResponse>(response, cancellationToken);
    }

    public async Task<AuthConfig> GetAuthConfigAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.GetAsync(Url("auth/config"), cancellationToken);
        return await ReadAsync<AuthConfig>(response, cancellationToken);
    }

    public async Task<AuthResponse> DevLoginAsync(
        string email,
        string name,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsJsonAsync(
            Url("auth/dev-login"),
            new { email, name },
            JsonOptions,
            cancellationToken);
        var session = await ReadAsync<AuthResponse>(response, cancellationToken);
        SetSession(session);
        return session;
    }

    public async Task<AuthResponse?> RefreshAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsync(Url("auth/refresh"), null, cancellationToken);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            ClearSession();
            return null;
        }

        var session = await ReadAsync<AuthResponse>(response, cancellationToken);
        SetSession(session);
        return session;
    }

    public async Task<User> GetMeAsync(CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(
            () => new HttpRequestMessage(HttpMethod.Get, "auth/me"),
            cancellationToken);
        var user = await ReadAsync<User>(response, cancellationToken);
        User = user;
        return user;
    }

    public async Task ValidateApiKeyAsync(CancellationToken cancellationToken = default)
    {
        User = await GetMeAsync(cancellationToken);
    }

    public async Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await _http.PostAsync(Url("auth/logout"), null, cancellationToken);
        }
        catch (HttpRequestException)
        {
            // The local session still needs to be cleared when the network is down.
        }
        finally
        {
            ClearSession();
        }
    }

    public async Task<IReadOnlyList<Profile>> GetProfilesAsync(
        CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(
            () => new HttpRequestMessage(HttpMethod.Get, "profiles"),
            cancellationToken);
        return await ReadAsync<List<Profile>>(response, cancellationToken);
    }

    public async Task<IReadOnlyList<Allocation>> GetAllocationsAsync(
        bool includeInactive = false,
        CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(
            () => new HttpRequestMessage(
                HttpMethod.Get,
                includeInactive ? "machines?all=true" : "machines"),
            cancellationToken);
        return await ReadAsync<List<Allocation>>(response, cancellationToken);
    }

    public async Task<Allocation> StartMachineAsync(
        string profileId,
        CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(
            () => new HttpRequestMessage(
                HttpMethod.Post,
                $"machines/start?profile={Uri.EscapeDataString(profileId)}"),
            cancellationToken);
        return await ReadAsync<Allocation>(response, cancellationToken);
    }

    public async Task<Allocation> StopMachineAsync(
        string allocationId,
        CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(
            () => new HttpRequestMessage(
                HttpMethod.Post,
                $"machines/{Uri.EscapeDataString(allocationId)}/stop"),
            cancellationToken);
        return await ReadAsync<Allocation>(response, cancellationToken);
    }

    public async Task<IReadOnlyList<Job>> GetJobsAsync(CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(
            () => new HttpRequestMessage(HttpMethod.Get, "jobs"),
            cancellationToken);
        return await ReadAsync<List<Job>>(response, cancellationToken);
    }

    public async Task<Job> DispatchJobAsync(
        NewJobRequest request,
        CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(
            () => new HttpRequestMessage(HttpMethod.Post, "jobs")
            {
                Content = JsonContent.Create(request, options: JsonOptions),
            },
            cancellationToken);
        return await ReadAsync<Job>(response, cancellationToken);
    }

    public async Task<Job> CancelJobAsync(
        string jobId,
        CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(
            () => new HttpRequestMessage(
                HttpMethod.Post,
                $"jobs/{Uri.EscapeDataString(jobId)}/cancel"),
            cancellationToken);
        return await ReadAsync<Job>(response, cancellationToken);
    }

    public async Task<Job> RetryJobAsync(
        string jobId,
        CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(
            () => new HttpRequestMessage(
                HttpMethod.Post,
                $"jobs/{Uri.EscapeDataString(jobId)}/retry"),
            cancellationToken);
        return await ReadAsync<Job>(response, cancellationToken);
    }

    public async Task<IReadOnlyList<UsagePoint>> GetUsageAsync(
        CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(
            () => new HttpRequestMessage(HttpMethod.Get, "usage"),
            cancellationToken);
        return await ReadAsync<List<UsagePoint>>(response, cancellationToken);
    }

    public async Task<IReadOnlyList<ProviderStatus>> GetProvidersAsync(
        CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(
            () => new HttpRequestMessage(HttpMethod.Get, "providers"),
            cancellationToken);
        return await ReadAsync<List<ProviderStatus>>(response, cancellationToken);
    }

    public void Dispose()
    {
        if (_ownsHttpClient)
        {
            _http.Dispose();
        }
    }

    private void SetSession(AuthResponse session)
    {
        _accessToken = session.AccessToken;
        User = session.User;
    }

    private void ClearSession()
    {
        _accessToken = null;
        User = null;
    }

    private void ApplyHeaders(HttpRequestMessage request)
    {
        if (request.RequestUri is { IsAbsoluteUri: false } relative)
        {
            request.RequestUri = new Uri(new Uri(_baseAddress + "/"), relative);
        }

        if (_accessToken is not null)
        {
            request.Headers.Authorization =
                new AuthenticationHeaderValue("Bearer", _accessToken);
        }

        if (_apiKey is not null)
        {
            request.Headers.TryAddWithoutValidation("X-API-Key", _apiKey);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(
        Func<HttpRequestMessage> requestFactory,
        CancellationToken cancellationToken)
    {
        var request = requestFactory();
        ApplyHeaders(request);
        var response = await _http.SendAsync(request, cancellationToken);
        if (response.StatusCode != HttpStatusCode.Unauthorized || _accessToken is null)
        {
            return response;
        }

        response.Dispose();
        try
        {
            await RefreshAsync(cancellationToken);
        }
        catch (ZipCloudApiException)
        {
            // Retry once without a session so the caller sees the real 401.
        }

        var retry = requestFactory();
        ApplyHeaders(retry);
        return await _http.SendAsync(retry, cancellationToken);
    }

    private Uri Url(string path) =>
        new(_baseAddress.TrimEnd('/') + "/" + path.TrimStart('/'));

    private static string NormalizeBaseAddress(string baseUrl) =>
        string.IsNullOrWhiteSpace(baseUrl)
            ? "http://localhost:5080"
            : baseUrl.Trim().TrimEnd('/');

    private static async Task<T> ReadAsync<T>(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new ZipCloudApiException(
                (int)response.StatusCode,
                string.IsNullOrWhiteSpace(body)
                    ? $"ZipCloud returned {(int)response.StatusCode}."
                    : body);
        }

        return JsonSerializer.Deserialize<T>(body, JsonOptions)
            ?? throw new ZipCloudApiException(
                (int)response.StatusCode,
                "ZipCloud returned an empty response.");
    }
}
