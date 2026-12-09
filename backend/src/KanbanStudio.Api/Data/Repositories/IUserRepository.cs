using KanbanStudio.Api.Data.Entities;

namespace KanbanStudio.Api.Data.Repositories;

public interface IUserRepository
{
    Task<User?> GetByUsernameAsync(string username, CancellationToken ct = default);
}
