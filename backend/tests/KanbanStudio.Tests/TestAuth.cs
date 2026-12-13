using System.Net.Http.Headers;
using System.Net.Http.Json;
using KanbanStudio.Api.Models;

namespace KanbanStudio.Tests;

public static class TestAuth
{
    /// <summary>A client signed in as the seeded Development user (user / password).</summary>
    public static Task<HttpClient> CreateAuthenticatedClientAsync(this CustomWebApplicationFactory factory) =>
        factory.CreateClientForAsync("user", "password");

    public static async Task<HttpClient> CreateClientForAsync(this CustomWebApplicationFactory factory, string username, string password)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { Username = username, Password = password });
        response.EnsureSuccessStatusCode();
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
        return client;
    }
}
