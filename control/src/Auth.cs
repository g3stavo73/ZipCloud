using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace ZipCloud.Control;

public sealed record AuthOptions(
    string JwtKey,
    string Issuer,
    string Audience,
    TimeSpan AccessTokenLifetime,
    TimeSpan RefreshTokenLifetime,
    string WebUrl,
    string TenantId,
    bool DevLoginEnabled,
    IReadOnlyList<AuthProvider> Providers)
{
    public bool IsProviderEnabled(string id) =>
        Providers.Any(provider =>
            provider.Enabled &&
            string.Equals(provider.Id, id, StringComparison.OrdinalIgnoreCase));

    public bool UseSecureCookies(bool requestIsHttps) =>
        requestIsHttps ||
        WebUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
}

public static class AuthConstants
{
    public const string RefreshCookie = "zipcloud_refresh";
    public const string ApiKeyHeader = "X-API-Key";
    public const string SmartScheme = "ZipCloudSmart";
    public const string ApiKeyScheme = "ZipCloudApiKey";

    public static CookieOptions RefreshCookieOptions(bool secure, DateTimeOffset? expires = null) =>
        new()
        {
            HttpOnly = true,
            Secure = secure,
            SameSite = SameSiteMode.Lax,
            Path = "/",
            IsEssential = true,
            Expires = expires,
        };
}

public sealed class JwtTokenService(AuthOptions options)
{
    public (string Token, int ExpiresIn) CreateAccessToken(User user)
    {
        var now = DateTimeOffset.UtcNow;
        var expires = now.Add(options.AccessTokenLifetime);
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim(JwtRegisteredClaimNames.Name, user.Name),
            new Claim("provider", user.Provider),
            new Claim("tenant_id", user.TenantId),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
        };
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.JwtKey)),
            SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: options.Issuer,
            audience: options.Audience,
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: expires.UtcDateTime,
            signingCredentials: credentials);

        return (new JwtSecurityTokenHandler().WriteToken(token), (int)options.AccessTokenLifetime.TotalSeconds);
    }
}

public sealed record AuthSession(
    string AccessToken,
    int ExpiresIn,
    string RefreshToken,
    DateTimeOffset RefreshExpiresAt);

public sealed class AuthService(
    Store store,
    JwtTokenService jwt,
    AuthOptions options)
{
    public AuthSession CreateSession(User user)
    {
        var access = jwt.CreateAccessToken(user);
        var refreshToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
        var expiresAt = DateTimeOffset.UtcNow.Add(options.RefreshTokenLifetime);
        store.InsertRefreshToken(new RefreshTokenRecord(
            $"rt-{Guid.NewGuid():N}",
            user.Id,
            Hash(refreshToken),
            DateTimeOffset.UtcNow,
            expiresAt,
            null));

        return new AuthSession(access.Token, access.ExpiresIn, refreshToken, expiresAt);
    }

    public User? ValidateRefreshToken(string token)
    {
        var record = store.GetRefreshToken(Hash(token));
        if (record is null || record.RevokedAt is not null || record.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            return null;
        }

        return store.GetUserById(record.UserId, options.TenantId);
    }

    public void RevokeRefreshToken(string token) => store.RevokeRefreshToken(Hash(token));

    private static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}

public static class ZipCloudAuth
{
    public static void AddZipCloudAuth(this WebApplicationBuilder builder)
    {
        var configuration = builder.Configuration;
        var jwtKey = configuration["ZIPCLOUD_JWT_KEY"];
        if (string.IsNullOrWhiteSpace(jwtKey))
        {
            jwtKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
            Console.Error.WriteLine(
                "ZIPCLOUD_JWT_KEY is not set; generated an ephemeral signing key. " +
                "Tokens will be invalid after a restart.");
        }

        var providers = new List<AuthProvider>
        {
            new(
                "microsoft",
                "Microsoft",
                IsConfigured(configuration, "ZIPCLOUD_MICROSOFT_CLIENT_ID", "ZIPCLOUD_MICROSOFT_CLIENT_SECRET")),
            new(
                "google",
                "Google",
                IsConfigured(configuration, "ZIPCLOUD_GOOGLE_CLIENT_ID", "ZIPCLOUD_GOOGLE_CLIENT_SECRET")),
        };
        var options = new AuthOptions(
            jwtKey,
            configuration["ZIPCLOUD_JWT_ISSUER"] ?? "zipcloud-control",
            configuration["ZIPCLOUD_JWT_AUDIENCE"] ?? "zipcloud-dashboard",
            TimeSpan.FromMinutes(int.TryParse(configuration["ZIPCLOUD_JWT_TTL_MINUTES"], out var minutes) ? minutes : 60),
            TimeSpan.FromDays(int.TryParse(configuration["ZIPCLOUD_REFRESH_TTL_DAYS"], out var days) ? days : 30),
            (configuration["ZIPCLOUD_WEB_URL"] ?? "http://localhost:4200").TrimEnd('/'),
            configuration["ZIPCLOUD_TENANT_ID"] ?? "default",
            string.Equals(configuration["ZIPCLOUD_ALLOW_DEV_LOGIN"], "true", StringComparison.OrdinalIgnoreCase),
            providers);

        builder.Services.AddSingleton(options);
        builder.Services.AddSingleton<JwtTokenService>();
        builder.Services.AddSingleton<AuthService>();
        builder.Services
            .AddAuthentication(authentication =>
            {
                authentication.DefaultScheme = AuthConstants.SmartScheme;
                authentication.DefaultChallengeScheme = AuthConstants.SmartScheme;
            })
            .AddPolicyScheme(AuthConstants.SmartScheme, "API key or JWT", policy =>
            {
                policy.ForwardDefaultSelector = context =>
                    context.Request.Headers.ContainsKey(AuthConstants.ApiKeyHeader)
                        ? AuthConstants.ApiKeyScheme
                        : JwtBearerDefaults.AuthenticationScheme;
            })
            .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(
                AuthConstants.ApiKeyScheme,
                _ => { })
            .AddJwtBearer(jwt =>
            {
                jwt.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = options.Issuer,
                    ValidateAudience = true,
                    ValidAudience = options.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.JwtKey)),
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = "name",
                };
            })
            .AddCookie(CookieAuthenticationDefaults.AuthenticationScheme, cookie =>
            {
                cookie.Cookie.Name = "zipcloud_oidc";
                cookie.Cookie.HttpOnly = true;
                cookie.Cookie.SameSite = SameSiteMode.Lax;
                cookie.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            });

        if (providers[0].Enabled)
        {
            AddOidc(
                builder,
                "microsoft",
                $"https://login.microsoftonline.com/{configuration["ZIPCLOUD_MICROSOFT_TENANT"] ?? "common"}/v2.0",
                configuration["ZIPCLOUD_MICROSOFT_CLIENT_ID"]!,
                configuration["ZIPCLOUD_MICROSOFT_CLIENT_SECRET"]!);
        }
        if (providers[1].Enabled)
        {
            AddOidc(
                builder,
                "google",
                "https://accounts.google.com",
                configuration["ZIPCLOUD_GOOGLE_CLIENT_ID"]!,
                configuration["ZIPCLOUD_GOOGLE_CLIENT_SECRET"]!);
        }

        builder.Services.AddAuthorization();
    }

    private static bool IsConfigured(
        IConfiguration configuration,
        string clientIdKey,
        string clientSecretKey) =>
        !string.IsNullOrWhiteSpace(configuration[clientIdKey]) &&
        !string.IsNullOrWhiteSpace(configuration[clientSecretKey]);

    private static void AddOidc(
        WebApplicationBuilder builder,
        string provider,
        string authority,
        string clientId,
        string clientSecret)
    {
        builder.Services
            .AddAuthentication()
            .AddOpenIdConnect(provider, options =>
            {
                options.Authority = authority;
                options.ClientId = clientId;
                options.ClientSecret = clientSecret;
                options.CallbackPath = $"/auth/callback/{provider}";
                options.ResponseType = "code";
                options.UsePkce = true;
                options.SaveTokens = false;
                options.GetClaimsFromUserInfoEndpoint = true;
                options.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                options.Scope.Clear();
                options.Scope.Add("openid");
                options.Scope.Add("profile");
                options.Scope.Add("email");
                options.TokenValidationParameters.NameClaimType = "name";
                options.Events = new OpenIdConnectEvents
                {
                    OnTicketReceived = context => CompleteExternalLoginAsync(context, provider),
                    OnRemoteFailure = context => FailExternalLoginAsync(context),
                };
            });
    }

    private static async Task CompleteExternalLoginAsync(
        TicketReceivedContext context,
        string provider)
    {
        var services = context.HttpContext.RequestServices;
        var store = services.GetRequiredService<Store>();
        var auth = services.GetRequiredService<AuthService>();
        var options = services.GetRequiredService<AuthOptions>();
        var principal = context.Principal;
        if (principal is null)
        {
            context.Response.Redirect($"{options.WebUrl}/login?error=missing_identity");
            context.HandleResponse();
            return;
        }

        var subject =
            principal.FindFirst(ClaimTypes.NameIdentifier)?.Value ??
            principal.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        var email =
            principal.FindFirst(ClaimTypes.Email)?.Value ??
            principal.FindFirst("email")?.Value ??
            principal.FindFirst("preferred_username")?.Value;
        if (string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(email))
        {
            context.Response.Redirect($"{options.WebUrl}/login?error=missing_email");
            context.HandleResponse();
            return;
        }

        var name =
            principal.FindFirst(ClaimTypes.Name)?.Value ??
            principal.FindFirst("name")?.Value ??
            email;
        var user = store.UpsertUser(options.TenantId, provider, subject, email, name);
        var session = auth.CreateSession(user);
        context.Response.Cookies.Append(
            AuthConstants.RefreshCookie,
            session.RefreshToken,
            AuthConstants.RefreshCookieOptions(
                options.UseSecureCookies(context.Request.IsHttps),
                session.RefreshExpiresAt));
        context.Response.Redirect($"{options.WebUrl}/auth/callback");
        context.HandleResponse();
        await Task.CompletedTask;
    }

    private static Task FailExternalLoginAsync(RemoteFailureContext context)
    {
        var options = context.HttpContext.RequestServices.GetRequiredService<AuthOptions>();
        var message = context.Failure?.Message ?? "external_login_failed";
        context.Response.Redirect(
            $"{options.WebUrl}/login?error={Uri.EscapeDataString(message)}");
        context.HandleResponse();
        return Task.CompletedTask;
    }
}

public sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IConfiguration configuration) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    private readonly string? _expected = configuration["ZIPCLOUD_API_KEY"];

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (string.IsNullOrWhiteSpace(_expected))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var provided = Request.Headers[AuthConstants.ApiKeyHeader].ToString();
        if (string.IsNullOrEmpty(provided))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var expectedBytes = Encoding.UTF8.GetBytes(_expected);
        var actualBytes = Encoding.UTF8.GetBytes(provided);
        if (actualBytes.Length != expectedBytes.Length ||
            !CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes))
        {
            return Task.FromResult(AuthenticateResult.Fail("invalid API key"));
        }

        var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.Name, "service"),
                new Claim(ClaimTypes.Role, "service"),
            ],
            Scheme.Name);
        return Task.FromResult(
            AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
    }
}
