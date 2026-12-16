using KanbanStudio.Api.Security;
using Xunit;

namespace KanbanStudio.Tests;

public class SecurityHeadersTests
{
    [Theory]
    [InlineData("/")]
    [InlineData("/api/health")]
    [InlineData("/api/kanban")]
    public async Task EveryResponse_CarriesTheSecurityHeaders(string path)
    {
        using var factory = new CustomWebApplicationFactory();
        var response = await factory.CreateClient().GetAsync(path);

        Assert.Equal(SecurityHeaders.ContentSecurityPolicy, Single(response, "Content-Security-Policy"));
        Assert.Equal("nosniff", Single(response, "X-Content-Type-Options"));
        Assert.Equal("DENY", Single(response, "X-Frame-Options"));
        Assert.Equal("strict-origin-when-cross-origin", Single(response, "Referrer-Policy"));
    }

    [Fact]
    public async Task Policy_AllowsOnlyThisOrigin_AndNoFraming()
    {
        using var factory = new CustomWebApplicationFactory();
        var csp = Single(await factory.CreateClient().GetAsync("/"), "Content-Security-Policy");

        Assert.Contains("script-src 'self';", csp);
        Assert.Contains("frame-ancestors 'none'", csp);
        Assert.DoesNotContain("unsafe-inline", csp);
        Assert.DoesNotContain("unsafe-eval", csp);
    }

    [Fact]
    public async Task Hsts_IsSentOverHttps_OutsideDevelopment()
    {
        using var factory = new CustomWebApplicationFactory { Environment = "Production" };
        var client = factory.CreateClient();

        var request = new HttpRequestMessage(HttpMethod.Get, "/api/health");
        request.Headers.Add("X-Forwarded-Proto", "https");
        var overHttps = await client.SendAsync(request);
        var overHttp = await client.GetAsync("/api/health");

        Assert.Equal(SecurityHeaders.StrictTransportSecurity, Single(overHttps, "Strict-Transport-Security"));
        Assert.False(overHttp.Headers.Contains("Strict-Transport-Security"));
    }

    [Fact]
    public async Task Hsts_IsNotSentInDevelopment()
    {
        using var factory = new CustomWebApplicationFactory();
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/health");
        request.Headers.Add("X-Forwarded-Proto", "https");

        var response = await factory.CreateClient().SendAsync(request);

        Assert.False(response.Headers.Contains("Strict-Transport-Security"));
    }

    private static string Single(HttpResponseMessage response, string name) =>
        Assert.Single(response.Headers.TryGetValues(name, out var values) ? values : response.Content.Headers.GetValues(name));
}
