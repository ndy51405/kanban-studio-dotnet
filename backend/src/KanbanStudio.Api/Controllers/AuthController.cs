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

    public AuthController(IUserRepository users)
    {
        _users = users;
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest payload, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(payload.Username))
        {
            return StatusCode(401, new { detail = "Invalid username or password" });
        }

        var user = await _users.GetByUsernameAsync(payload.Username, ct);
        if (user == null || !PasswordHasher.Verify(payload.Password, user.PasswordHash))
        {
            return StatusCode(401, new { detail = "Invalid username or password" });
        }

        return Ok(new LoginResponse { Username = payload.Username, Status = "ok" });
    }
}
