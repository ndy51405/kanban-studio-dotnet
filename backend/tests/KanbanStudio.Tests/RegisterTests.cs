using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using KanbanStudio.Api.Data;
using KanbanStudio.Api.Models;

namespace KanbanStudio.Tests;

public class RegisterTests
{
    [Fact]
    public async Task Register_CreatesAccountWithItsOwnSampleBoard()
    {
        using var factory = new CustomWebApplicationFactory();
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest { Username = "interviewer", Password = "s3cure-pass" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var session = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.Equal("interviewer", session!.Username);

        // The returned token works right away and shows a fresh sample board.
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
        var board = await client.GetFromJsonAsync<BoardData>("/api/kanban");
        Assert.Equal(8, board!.Cards.Count);

        // And the new account can sign in later.
        var login = await factory.CreateClientForAsync("interviewer", "s3cure-pass");
        Assert.NotNull(login.DefaultRequestHeaders.Authorization);
    }

    [Fact]
    public async Task Register_ExistingUsername_Returns409()
    {
        using var factory = new CustomWebApplicationFactory();
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest { Username = "user", Password = "another-password" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var doc = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("That username is already taken.", doc.GetProperty("detail").GetString());
    }

    [Theory]
    [InlineData("ab", "long-enough-password")]
    [InlineData("has space", "long-enough-password")]
    [InlineData("valid_name", "short")]
    public async Task Register_InvalidInput_Returns422(string username, string password)
    {
        using var factory = new CustomWebApplicationFactory();
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest { Username = username, Password = password });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Register_WhileSignedIn_CreatesSeparateTenant()
    {
        using var factory = new CustomWebApplicationFactory();
        var client = await factory.CreateAuthenticatedClientAsync();

        var response = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest { Username = "second", Password = "second-password" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }
}

public class PasswordHasherTests
{
    [Fact]
    public void Hash_VerifiesOnlyTheRightPassword()
    {
        var hash = PasswordHasher.Hash("correct horse");

        Assert.StartsWith("pbkdf2-sha256$", hash);
        Assert.True(PasswordHasher.Verify("correct horse", hash));
        Assert.False(PasswordHasher.Verify("wrong horse", hash));
    }

    [Fact]
    public void Verify_AcceptsLegacySha256Hashes()
    {
        // salt "abcd", SHA-256 of "abcd:password"
        var legacy = "abcd:" + Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData("abcd:password"u8.ToArray())).ToLowerInvariant();

        Assert.True(PasswordHasher.Verify("password", legacy));
        Assert.False(PasswordHasher.Verify("nope", legacy));
    }

    [Theory]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("pbkdf2-sha256$x$y$z")]
    [InlineData("pbkdf2-sha256$1000$!!!$!!!")]
    public void Verify_MalformedHash_ReturnsFalse(string stored)
    {
        Assert.False(PasswordHasher.Verify("password", stored));
    }
}
