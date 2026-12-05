using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;

namespace ZipCloud.Control;

public static class AuthEndpoints
{
    public static void MapZipCloudAuth(this WebApplication app)
    {
        var auth = app.MapGroup("/auth");

        auth.MapGet("/config", (AuthOptions options) =>
                Results.Ok(new AuthConfig(options.Providers, options.DevLoginEnabled)))
            .AllowAnonymous();

        auth.MapGet("/login/{provider}", (string provider, AuthOptions options) =>
            {
                if (!options.IsProviderEnabled(provider))
                {
                    return Results.NotFound(new
                    {
                        error = $"provider '{provider}' is not configured",
                        providers = options.Providers,
                    });
                }

                return Results.Challenge(
                    new AuthenticationProperties { RedirectUri = $"{options.WebUrl}/auth/callback" },
                    new[] { provider.ToLowerInvariant() });
            })
            .AllowAnonymous();

        auth.MapPost("/dev-login", (
                DevLoginRequest request,
                Store store,
                AuthService authService,
                AuthOptions options,
                HttpContext context) =>
            {
                if (!options.DevLoginEnabled)
                {
                    return Results.NotFound(new { error = "development login is disabled" });
                }

                var email = request.Email?.Trim().ToLowerInvariant();
                if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
                {
                    return Results.BadRequest(new { error = "a valid email is required" });
                }

                var name = string.IsNullOrWhiteSpace(request.Name)
                    ? email.Split('@')[0]
                    : request.Name.Trim();
                var user = store.UpsertUser(options.TenantId, "development", email, email, name);
                return SessionResponse(context, options, authService, user);
            })
            .AllowAnonymous();

        auth.MapPost("/refresh", (
                HttpContext context,
                AuthService authService,
                AuthOptions options) =>
            {
                var refreshToken = context.Request.Cookies[AuthConstants.RefreshCookie];
                if (string.IsNullOrWhiteSpace(refreshToken))
                {
                    return Results.Unauthorized();
                }

                var user = authService.ValidateRefreshToken(refreshToken);
                if (user is null)
                {
                    context.Response.Cookies.Delete(
                        AuthConstants.RefreshCookie,
                        AuthConstants.RefreshCookieOptions(
                            options.UseSecureCookies(context.Request.IsHttps)));
                    return Results.Unauthorized();
                }

                authService.RevokeRefreshToken(refreshToken);
                return SessionResponse(context, options, authService, user);
            })
            .AllowAnonymous();

        auth.MapPost("/logout", (
                HttpContext context,
                AuthService authService,
                AuthOptions options) =>
            {
                var refreshToken = context.Request.Cookies[AuthConstants.RefreshCookie];
                if (!string.IsNullOrWhiteSpace(refreshToken))
                {
                    authService.RevokeRefreshToken(refreshToken);
                }

                context.Response.Cookies.Delete(
                    AuthConstants.RefreshCookie,
                    AuthConstants.RefreshCookieOptions(
                        options.UseSecureCookies(context.Request.IsHttps)));
                return Results.NoContent();
            })
            .AllowAnonymous();

        auth.MapGet("/me", (HttpContext context, Store store, AuthOptions options) =>
            {
                var userId =
                    context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ??
                    context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                var user = string.IsNullOrWhiteSpace(userId)
                    ? null
                    : store.GetUserById(userId, options.TenantId);
                return user is null
                    ? Results.Unauthorized()
                    : Results.Ok(ToDto(user));
            })
            .RequireAuthorization();
    }

    private static IResult SessionResponse(
        HttpContext context,
        AuthOptions options,
        AuthService authService,
        User user)
    {
        var session = authService.CreateSession(user);
        context.Response.Cookies.Append(
            AuthConstants.RefreshCookie,
            session.RefreshToken,
            AuthConstants.RefreshCookieOptions(
                options.UseSecureCookies(context.Request.IsHttps),
                session.RefreshExpiresAt));
        return Results.Ok(new AuthResponse(session.AccessToken, session.ExpiresIn, ToDto(user)));
    }

    private static UserDto ToDto(User user) =>
        new(user.Id, user.Email, user.Name, user.Provider, user.TenantId);
}
