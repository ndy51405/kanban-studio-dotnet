using KanbanStudio.Api.Data.Entities;

namespace KanbanStudio.Api.Data.Repositories;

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
    /// Replaces the user's Theme and Locale (null clears a choice). Scoped to the current tenant.
    /// Returns the updated user, or null when the user does not exist in this tenant.
    /// </summary>
    Task<User?> UpdatePreferencesAsync(long userId, string? theme, string? locale, CancellationToken ct = default);
}
