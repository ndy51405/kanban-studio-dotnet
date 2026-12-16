using System.Text.RegularExpressions;
using KanbanStudio.Api.Auth;
using KanbanStudio.Api.Data;
using KanbanStudio.Api.Data.Entities;
using KanbanStudio.Api.Data.Repositories;
using KanbanStudio.Api.Localization;
using KanbanStudio.Api.Models;
using Microsoft.AspNetCore.Authorization;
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
    private readonly GuestAllowance _guestAllowance;

    public AuthController(IUserRepository users, JwtTokenService tokens, GuestAllowance guestAllowance)
    {
        _users = users;
        _tokens = tokens;
        _guestAllowance = guestAllowance;
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest payload, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(payload.Username))
        {
            return InvalidCredentials();
        }

        var user = await _users.GetByUsernameAsync(payload.Username.Trim(), ct);
        // A Guest has no password, so password sign-in is always refused for one (docs/adr/0005).
        if (user == null || user.IsGuest || !PasswordHasher.Verify(payload.Password, user.PasswordHash))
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
        var password = payload.Password ?? string.Empty;
        if (CheckCredentials(username, password) is { } invalid)
        {
            return invalid;
        }

        var user = await _users.RegisterAsync(username, PasswordHasher.Hash(password), Locales.Normalize(payload.Locale), ct);
        if (user == null)
        {
            return UsernameTaken();
        }

        return StatusCode(StatusCodes.Status201Created, SignedIn(user));
    }

    /// <summary>
    /// Creates a Guest in a new tenant of its own (with a sample board in the given Locale) and signs it in
    /// (docs/adr/0005). Each client IP may create a limited number per day.
    /// </summary>
    [HttpPost("guest")]
    public async Task<IActionResult> Guest([FromBody] GuestRequest? payload, CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (!_guestAllowance.TryTake(ip))
        {
            return StatusCode(StatusCodes.Status429TooManyRequests,
                new { detail = "Too many guest sessions from this network today. Please register or try again tomorrow." });
        }

        var user = await _users.CreateGuestAsync(Locales.Normalize(payload?.Locale), ct);
        return StatusCode(StatusCodes.Status201Created, SignedIn(user));
    }

    /// <summary>
    /// Turns the signed-in Guest into a Registered User with this name and password; the board stays. Returns a new
    /// token without the guest claim.
    /// </summary>
    [Authorize]
    [HttpPost("upgrade")]
    public async Task<IActionResult> Upgrade([FromBody] UpgradeRequest payload, CancellationToken ct)
    {
        if (!User.IsGuest())
        {
            return NotAGuest();
        }

        var username = payload.Username?.Trim() ?? string.Empty;
        var password = payload.Password ?? string.Empty;
        if (CheckCredentials(username, password) is { } invalid)
        {
            return invalid;
        }

        var result = await _users.UpgradeGuestAsync(User.GetUserId(), username, PasswordHasher.Hash(password), ct);
        return result.Outcome switch
        {
            GuestUpgradeOutcome.Upgraded => Ok(SignedIn(result.User!)),
            GuestUpgradeOutcome.UsernameTaken => UsernameTaken(),
            // A Guest token can outlive its upgrade; the row decides, not the claim.
            GuestUpgradeOutcome.NotAGuest => NotAGuest(),
            _ => NotFound(new { detail = "User not found" }),
        };
    }

    private ObjectResult? CheckCredentials(string username, string password)
    {
        if (!UsernamePattern().IsMatch(username))
        {
            return UnprocessableEntity(new { detail = "Username must be 3-32 characters: letters, digits, '.', '_' or '-'." });
        }
        if (password.Length is < MinPasswordLength or > MaxPasswordLength)
        {
            return UnprocessableEntity(new { detail = $"Password must be {MinPasswordLength}-{MaxPasswordLength} characters." });
        }
        return null;
    }

    private LoginResponse SignedIn(User user)
    {
        var issued = _tokens.Issue(user);
        return new LoginResponse
        {
            Username = user.Username,
            Token = issued.Token,
            ExpiresAt = issued.ExpiresAt,
            IsGuest = user.IsGuest,
            Preferences = new Preferences { Theme = user.Theme, Locale = user.Locale },
        };
    }

    private ObjectResult InvalidCredentials() =>
        StatusCode(StatusCodes.Status401Unauthorized, new { detail = "Invalid username or password" });

    private ConflictObjectResult UsernameTaken() => Conflict(new { detail = "That username is already taken." });

    private ObjectResult NotAGuest() =>
        StatusCode(StatusCodes.Status403Forbidden, new { detail = "Only a guest can be saved as an account." });

    [GeneratedRegex("^[A-Za-z0-9._-]{3,32}$")]
    private static partial Regex UsernamePattern();
}
