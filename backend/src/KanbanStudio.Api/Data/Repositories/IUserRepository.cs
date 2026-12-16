using KanbanStudio.Api.Data.Entities;

namespace KanbanStudio.Api.Data.Repositories;

public enum GuestUpgradeOutcome
{
    Upgraded,
    NotFound,
    NotAGuest,
    UsernameTaken,
}

public record GuestUpgradeResult(GuestUpgradeOutcome Outcome, User? User = null);

public interface IUserRepository
{
    /// <summary>Finds a user in any tenant (usernames are globally unique).</summary>
    Task<User?> GetByUsernameAsync(string username, CancellationToken ct = default);

    /// <summary>
    /// Creates a new tenant with this user as its first member and a sample board in <paramref name="locale"/>.
    /// Returns null when the username is already taken.
    /// </summary>
    Task<User?> RegisterAsync(string username, string passwordHash, string? locale, CancellationToken ct = default);

    /// <summary>
    /// Creates a Guest (docs/adr/0005): a new tenant with a user named <c>guest-</c> plus 8 random characters, no
    /// password, and a sample board in <paramref name="locale"/>. A name that is already taken is drawn again.
    /// </summary>
    Task<User> CreateGuestAsync(string? locale, CancellationToken ct = default);

    /// <summary>
    /// Turns the Guest <paramref name="userId"/> of the current tenant into a Registered User with this name and
    /// password, keeping its board.
    /// </summary>
    Task<GuestUpgradeResult> UpgradeGuestAsync(long userId, string username, string passwordHash, CancellationToken ct = default);

    /// <summary>
    /// Replaces the user's Theme and Locale (null clears a choice). Scoped to the current tenant.
    /// Returns the updated user, or null when the user does not exist in this tenant.
    /// </summary>
    Task<User?> UpdatePreferencesAsync(long userId, string? theme, string? locale, CancellationToken ct = default);
}
