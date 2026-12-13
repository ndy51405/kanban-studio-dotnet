using KanbanStudio.Api.Data.Entities;

namespace KanbanStudio.Api.Data.Repositories;

public interface IUserRepository
{
    /// <summary>Finds a user in any tenant (usernames are globally unique).</summary>
    Task<User?> GetByUsernameAsync(string username, CancellationToken ct = default);
}
