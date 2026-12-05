using Xunit;
using ZipCloud.Control;

namespace ZipCloud.Control.Tests;

public sealed class AuthOptionsTests
{
    private static AuthOptions Options(string webUrl) =>
        new(
            "test-only-jwt-signing-key-with-at-least-32-bytes",
            "zipcloud-control",
            "zipcloud-dashboard",
            TimeSpan.FromMinutes(60),
            TimeSpan.FromDays(30),
            webUrl,
            "default",
            false,
            []);

    [Theory]
    [InlineData("https://console.example.com", false, true)]
    [InlineData("https://console.example.com", true, true)]
    [InlineData("http://localhost:4200", false, false)]
    [InlineData("http://localhost:4200", true, true)]
    public void SecureCookiesFollowHttpsWebUrlOrRequest(
        string webUrl,
        bool requestIsHttps,
        bool expected) =>
        Assert.Equal(expected, Options(webUrl).UseSecureCookies(requestIsHttps));
}
