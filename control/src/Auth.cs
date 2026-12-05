using System.Security.Cryptography;
using System.Text;

namespace ZipCloud.Control;

public static class ApiKeyAuth
{
    public static void UseOptionalApiKey(this WebApplication app, string? expectedKey)
    {
        if (string.IsNullOrWhiteSpace(expectedKey))
        {
            app.Logger.LogWarning(
                "ZIPCLOUD_API_KEY is not set; the control plane is running without authentication. " +
                "Use this only on localhost.");
            return;
        }

        var expected = Encoding.UTF8.GetBytes(expectedKey);
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.Equals("/health", StringComparison.OrdinalIgnoreCase))
            {
                await next();
                return;
            }

            var provided = context.Request.Headers["X-API-Key"].ToString();
            var actual = Encoding.UTF8.GetBytes(provided);
            if (actual.Length != expected.Length ||
                !CryptographicOperations.FixedTimeEquals(actual, expected))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsJsonAsync(new { error = "missing or invalid X-API-Key" });
                return;
            }

            await next();
        });
    }
}
