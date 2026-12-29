using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using KanbanStudio.Api.Models;
using Microsoft.IdentityModel.JsonWebTokens;
using Xunit;

namespace KanbanStudio.Tests;

public class AuthTests
{
    [Fact]
    public async Task Login_Success_ReturnsSignedToken()
    {
        using var factory = new CustomWebApplicationFactory();
        var client = factory.CreateClient();

        var payload = new LoginRequest { Username = "user", Password = "password" };
        var response = await client.PostAsJsonAsync("/api/auth/login", payload);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(result);
        Assert.Equal("user", result.Username);
        Assert.True(result.ExpiresAt > DateTimeOffset.UtcNow);

        var token = new JsonWebToken(result.Token);
        Assert.Equal("kanban-studio", token.Issuer);
        Assert.Equal("user", token.GetClaim(JwtRegisteredClaimNames.UniqueName).Value);
    }

    [Fact]
    public async Task Login_InvalidPassword_Returns401WithDetail()
    {
        using var factory = new CustomWebApplicationFactory();
        var client = factory.CreateClient();

        var payload = new LoginRequest { Username = "user", Password = "wrongpassword" };
        var response = await client.PostAsJsonAsync("/api/auth/login", payload);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var doc = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Invalid username or password", doc.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Login_NonExistentUser_Returns401WithDetail()
    {
        using var factory = new CustomWebApplicationFactory();
        var client = factory.CreateClient();

        var payload = new LoginRequest { Username = "nonexistent", Password = "password" };
        var response = await client.PostAsJsonAsync("/api/auth/login", payload);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var doc = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Invalid username or password", doc.GetProperty("detail").GetString());
    }

    [Theory]
    [InlineData("GET", "/api/kanban")]
    [InlineData("GET", "/api/boards")]
    [InlineData("POST", "/api/kanban/undo-ai")]
    [InlineData("POST", "/api/chat")]
    public async Task ProtectedEndpoints_WithoutToken_Return401(string method, string path)
    {
        using var factory = new CustomWebApplicationFactory();
        var client = factory.CreateClient();

        var request = new HttpRequestMessage(new HttpMethod(method), path)
        {
            Content = method == "GET" ? null : JsonContent.Create(new { }),
        };
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ProtectedEndpoint_WithTamperedToken_Returns401()
    {
        using var factory = new CustomWebApplicationFactory();
        var client = await factory.CreateAuthenticatedClientAsync();

        // Change one character in the middle of the signature (the last one may only hold padding bits).
        var token = client.DefaultRequestHeaders.Authorization!.Parameter!;
        var i = token.LastIndexOf('.') + 10;
        var tampered = token[..i] + (token[i] == 'A' ? 'B' : 'A') + token[(i + 1)..];
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tampered);

        var response = await client.GetAsync("/api/kanban");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
