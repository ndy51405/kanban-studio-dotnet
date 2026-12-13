using KanbanStudio.Api.Auth;
using KanbanStudio.Api.Data;
using KanbanStudio.Api.Data.Repositories;
using KanbanStudio.Api.Models;
using Microsoft.AspNetCore.Mvc;

namespace KanbanStudio.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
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

        var issued = _tokens.Issue(user);
        return Ok(new LoginResponse { Username = user.Username, Token = issued.Token, ExpiresAt = issued.ExpiresAt });
    }

    private ObjectResult InvalidCredentials() =>
        StatusCode(StatusCodes.Status401Unauthorized, new { detail = "Invalid username or password" });
}
