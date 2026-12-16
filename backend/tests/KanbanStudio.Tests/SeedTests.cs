using System.Net;
using System.Net.Http.Json;
using KanbanStudio.Api.Data;
using KanbanStudio.Api.Models;
using Xunit;

namespace KanbanStudio.Tests;

public class SeedTests
{
    [Fact]
    public async Task Production_StartsWithoutAnInitialPassword_AndCreatesNoDefaultUser()
    {
        using var factory = new CustomWebApplicationFactory { Environment = "Production" };
        var client = factory.CreateClient();

        var login = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequest { Username = DbInitializer.DefaultUsername, Password = "password" });

        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task Production_DemoAccount_IsRegisteredLikeAnyOther()
    {
        using var factory = new CustomWebApplicationFactory { Environment = "Production" };
        var client = factory.CreateClient();

        var register = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest { Username = DbInitializer.DefaultUsername, Password = "demo-password-123" });
        var login = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequest { Username = DbInitializer.DefaultUsername, Password = "demo-password-123" });

        Assert.True(register.IsSuccessStatusCode, $"register returned {register.StatusCode}");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task Development_SeedsTheDefaultUser()
    {
        using var factory = new CustomWebApplicationFactory();

        var login = await factory.CreateClient().PostAsJsonAsync("/api/auth/login",
            new LoginRequest { Username = DbInitializer.DefaultUsername, Password = "password" });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }
}
