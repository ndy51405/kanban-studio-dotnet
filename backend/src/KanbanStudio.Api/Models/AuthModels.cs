using System.Text.Json.Serialization;

namespace KanbanStudio.Api.Models;

public class LoginRequest
{
    [JsonPropertyName("username")]
    public string Username { get; set; } = string.Empty;

    [JsonPropertyName("password")]
    public string Password { get; set; } = string.Empty;
}

public class LoginResponse
{
    [JsonPropertyName("username")]
    public string Username { get; set; } = string.Empty;

    /// <summary>JWT to send as <c>Authorization: Bearer &lt;token&gt;</c>.</summary>
    [JsonPropertyName("token")]
    public string Token { get; set; } = string.Empty;

    [JsonPropertyName("expiresAt")]
    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>True for a Guest, who can save the board as an account (docs/adr/0005).</summary>
    [JsonPropertyName("isGuest")]
    public bool IsGuest { get; set; }

    /// <summary>The user's saved Theme and Locale; each is null when never chosen (docs/adr/0003).</summary>
    [JsonPropertyName("preferences")]
    public Preferences Preferences { get; set; } = new();
}

public class RegisterRequest
{
    [JsonPropertyName("username")]
    public string Username { get; set; } = string.Empty;

    [JsonPropertyName("password")]
    public string Password { get; set; } = string.Empty;

    /// <summary>The interface Locale at sign-up; the Sample Board is written in it (docs/adr/0004).</summary>
    [JsonPropertyName("locale")]
    public string? Locale { get; set; }
}

/// <summary>Body of <c>POST /api/auth/guest</c>.</summary>
public class GuestRequest
{
    /// <summary>The interface Locale; the Guest's Sample Board is written in it (docs/adr/0004).</summary>
    [JsonPropertyName("locale")]
    public string? Locale { get; set; }
}

/// <summary>Body of <c>POST /api/auth/upgrade</c>: the name and password a Guest keeps their board under.</summary>
public class UpgradeRequest
{
    [JsonPropertyName("username")]
    public string Username { get; set; } = string.Empty;

    [JsonPropertyName("password")]
    public string Password { get; set; } = string.Empty;
}

/// <summary>A user's Theme and Locale. Also the body of <c>PUT /api/me/preferences</c>, which replaces both.</summary>
public class Preferences
{
    [JsonPropertyName("theme")]
    public string? Theme { get; set; }

    [JsonPropertyName("locale")]
    public string? Locale { get; set; }
}
