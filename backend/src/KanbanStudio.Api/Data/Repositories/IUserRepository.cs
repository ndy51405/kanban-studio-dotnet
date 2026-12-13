using KanbanStudio.Api.Data.Entities;

namespace KanbanStudio.Api.Data.Repositories;

public interface IUserRepository
{
    /// <summary>Finds a user in any tenant (usernames are globally unique).</summary>
    Task<User?> GetByUsernameAsync(string username, CancellationToken ct = default);

    /// <summary>
    /// Creates a new tenant with this user as its first member and a sample board.
    /// Returns null when the username is already taken.
    /// </summary>
    Task<User?> RegisterAsync(string username, string passwordHash, CancellationToken ct = default);
}
