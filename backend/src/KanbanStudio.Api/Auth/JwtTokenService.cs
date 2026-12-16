using System.Security.Claims;
using System.Text;
using KanbanStudio.Api.Data.Entities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace KanbanStudio.Api.Auth;

public sealed class JwtSettings
{
    public const string SigningKeyConfigKey = "Jwt:SigningKey";
    public const string Issuer = "kanban-studio";
    public const string Audience = "kanban-studio";
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(8);

    // Development only, so `dotnet run` and the tests work without a secret. Never used in Production.
    private const string DevelopmentSigningKey = "kanban-studio-development-signing-key-not-for-production";

    public required SymmetricSecurityKey SigningKey { get; init; }

    /// <summary>
    /// Reads <c>Jwt:SigningKey</c> (env <c>Jwt__SigningKey</c>). Outside Development a missing key, or one under
    /// 32 bytes, stops startup.
    /// </summary>
    public static JwtSettings FromConfiguration(IConfiguration configuration, IHostEnvironment environment)
    {
        var key = configuration[SigningKeyConfigKey];
        if (string.IsNullOrWhiteSpace(key))
        {
            if (!environment.IsDevelopment())
            {
                throw new InvalidOperationException($"{SigningKeyConfigKey} must be set outside Development.");
            }
            key = DevelopmentSigningKey;
        }

        var bytes = Encoding.UTF8.GetBytes(key);
        if (bytes.Length < 32)
        {
            throw new InvalidOperationException($"{SigningKeyConfigKey} must be at least 32 bytes.");
        }

        return new JwtSettings { SigningKey = new SymmetricSecurityKey(bytes) };
    }

    public TokenValidationParameters ValidationParameters() => new()
    {
        ValidIssuer = Issuer,
        ValidAudience = Audience,
        IssuerSigningKey = SigningKey,
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        NameClaimType = JwtRegisteredClaimNames.UniqueName,
        ClockSkew = TimeSpan.FromMinutes(1),
    };
}

public record IssuedToken(string Token, DateTimeOffset ExpiresAt);

public class JwtTokenService
{
    public const string TenantIdClaim = "tenant_id";

    /// <summary>Present, with the value <c>true</c>, only in a Guest's token (docs/adr/0005).</summary>
    public const string GuestClaim = "guest";

    private readonly JwtSettings _settings;
    private readonly TimeProvider _time;

    public JwtTokenService(JwtSettings settings, TimeProvider time)
    {
        _settings = settings;
        _time = time;
    }

    public IssuedToken Issue(User user)
    {
        var now = _time.GetUtcNow();
        var expires = now.Add(JwtSettings.Lifetime);

        List<Claim> claims =
        [
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.UniqueName, user.Username),
            new Claim(TenantIdClaim, user.TenantId.ToString()),
        ];
        if (user.IsGuest)
        {
            claims.Add(new Claim(GuestClaim, "true"));
        }

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = JwtSettings.Issuer,
            Audience = JwtSettings.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            SigningCredentials = new SigningCredentials(_settings.SigningKey, SecurityAlgorithms.HmacSha256),
            Subject = new ClaimsIdentity(claims),
        };

        return new IssuedToken(new JsonWebTokenHandler().CreateToken(descriptor), expires);
    }
}

public static class ClaimsPrincipalExtensions
{
    /// <summary>The signed-in user's name, from a token this API issued.</summary>
    public static string GetUsername(this ClaimsPrincipal principal) =>
        principal.FindFirstValue(JwtRegisteredClaimNames.UniqueName)
        ?? throw new InvalidOperationException("The token has no username claim.");

    /// <summary>The signed-in user's id, from a token this API issued.</summary>
    public static long GetUserId(this ClaimsPrincipal principal) =>
        long.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out var id)
            ? id
            : throw new InvalidOperationException("The token has no user id claim.");

    /// <summary>Whether the token was issued to a Guest.</summary>
    public static bool IsGuest(this ClaimsPrincipal principal) =>
        principal.FindFirstValue(JwtTokenService.GuestClaim) == "true";

    /// <summary>The tenant from a token this API issued, or null for anonymous requests.</summary>
    public static long? GetTenantId(this ClaimsPrincipal principal) =>
        long.TryParse(principal.FindFirstValue(JwtTokenService.TenantIdClaim), out var id) ? id : null;
}
