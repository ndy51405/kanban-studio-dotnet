using System.Text.RegularExpressions;
using KanbanStudio.Api.Auth;
using KanbanStudio.Api.Data;
using KanbanStudio.Api.Data.Entities;
using KanbanStudio.Api.Data.Repositories;
using KanbanStudio.Api.Localization;
using KanbanStudio.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace KanbanStudio.Api.Controllers;

[ApiController]
[Route("api/auth")]
[EnableRateLimiting(RateLimits.Auth)]
public partial class AuthController : ControllerBase
{
    public const int MinPasswordLength = 8;
    public const int MaxPasswordLength = 128;

    private readonly IUserRepository _users;
    private readonly JwtTokenService _tokens;

    public AuthController(IUserRepository users, JwtTokenService tokens)
    {
        _users = users;
        _tokens = tokens;
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest payload, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(payload.Username))
        {
            return InvalidCredentials();
        }

        var user = await _users.GetByUsernameAsync(payload.Username.Trim(), ct);
        if (user == null || !PasswordHasher.Verify(payload.Password, user.PasswordHash))
        {
            return InvalidCredentials();
        }

        return Ok(SignedIn(user));
    }

    /// <summary>Creates an account in a new tenant of its own (with a sample board) and signs it in.</summary>
    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest payload, CancellationToken ct)
    {
        var username = payload.Username?.Trim() ?? string.Empty;
        if (!UsernamePattern().IsMatch(username))
        {
            return UnprocessableEntity(new { detail = "Username must be 3-32 characters: letters, digits, '.', '_' or '-'." });
        }

        var password = payload.Password ?? string.Empty;
        if (password.Length is < MinPasswordLength or > MaxPasswordLength)
        {
            return UnprocessableEntity(new { detail = $"Password must be {MinPasswordLength}-{MaxPasswordLength} characters." });
        }

        var user = await _users.RegisterAsync(username, PasswordHasher.Hash(password), Locales.Normalize(payload.Locale), ct);
        if (user == null)
        {
            return Conflict(new { detail = "That username is already taken." });
        }

        return StatusCode(StatusCodes.Status201Created, SignedIn(user));
    }

    private LoginResponse SignedIn(User user)
    {
        var issued = _tokens.Issue(user);
        return new LoginResponse
        {
            Username = user.Username,
            Token = issued.Token,
            ExpiresAt = issued.ExpiresAt,
            Preferences = new Preferences { Theme = user.Theme, Locale = user.Locale },
        };
    }

    private ObjectResult InvalidCredentials() =>
        StatusCode(StatusCodes.Status401Unauthorized, new { detail = "Invalid username or password" });

    [GeneratedRegex("^[A-Za-z0-9._-]{3,32}$")]
    private static partial Regex UsernamePattern();
}
