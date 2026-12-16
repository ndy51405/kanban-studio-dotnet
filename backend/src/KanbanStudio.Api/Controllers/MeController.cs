using System.Text.RegularExpressions;
using KanbanStudio.Api.Auth;
using KanbanStudio.Api.Data.Repositories;
using KanbanStudio.Api.Localization;
using KanbanStudio.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KanbanStudio.Api.Controllers;

/// <summary>The signed-in user's own settings.</summary>
[ApiController]
[Authorize]
[Route("api/me")]
public partial class MeController : ControllerBase
{
    private readonly IUserRepository _users;

    public MeController(IUserRepository users)
    {
        _users = users;
    }

    /// <summary>
    /// Replaces the user's Theme and Locale; null clears a choice. The Theme is checked by shape only: the list of
    /// Themes lives in the frontend, which falls back to Default for an id it does not know (docs/adr/0001).
    /// </summary>
    [HttpPut("preferences")]
    public async Task<IActionResult> UpdatePreferences([FromBody] Preferences? payload, CancellationToken ct)
    {
        if (payload == null)
        {
            return UnprocessableEntity(new { detail = "A body with 'theme' and 'locale' is required." });
        }
        if (payload.Theme != null && !ThemeIdPattern().IsMatch(payload.Theme))
        {
            return UnprocessableEntity(new { detail = "Theme must be 2-32 characters: lowercase letters, digits or '-', starting with a letter." });
        }
        if (payload.Locale != null && !Locales.IsSupported(payload.Locale))
        {
            return UnprocessableEntity(new { detail = $"Locale must be one of: {string.Join(", ", Locales.Supported)}." });
        }

        var user = await _users.UpdatePreferencesAsync(User.GetUserId(), payload.Theme, payload.Locale, ct);
        if (user == null)
        {
            return NotFound(new { detail = "User not found" });
        }

        return Ok(new Preferences { Theme = user.Theme, Locale = user.Locale });
    }

    [GeneratedRegex("^[a-z][a-z0-9-]{1,31}$")]
    private static partial Regex ThemeIdPattern();
}
