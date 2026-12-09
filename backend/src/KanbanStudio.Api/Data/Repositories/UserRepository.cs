using KanbanStudio.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace KanbanStudio.Api.Data.Repositories;

public class UserRepository : IUserRepository
{
    private readonly KanbanDbContext _db;

    public UserRepository(KanbanDbContext db)
    {
        _db = db;
    }

    public Task<User?> GetByUsernameAsync(string username, CancellationToken ct = default) =>
        _db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Username == username, ct);
}
