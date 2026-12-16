using KanbanStudio.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace KanbanStudio.Api.Data.Repositories;

public class UserRepository : IUserRepository
{
    private readonly KanbanDbContext _db;

    public UserRepository(KanbanDbContext db)
    {
        _db = db;
    }

    // Sign-in happens before there is a tenant, so this lookup deliberately spans all tenants.
    public Task<User?> GetByUsernameAsync(string username, CancellationToken ct = default) =>
        _db.Users.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(u => u.Username == username, ct);

    public async Task<User?> RegisterAsync(string username, string passwordHash, string? locale, CancellationToken ct = default)
    {
        if (await _db.Users.IgnoreQueryFilters().AnyAsync(u => u.Username == username, ct))
        {
            return null;
        }

        var user = TenantProvisioning.AddTenantWithOwner(_db, username, passwordHash, locale);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Lost a race with another registration of the same name.
            _db.ChangeTracker.Clear();
            return null;
        }
        return user;
    }

    // The tenant query filter applies, so a token can only change users of its own tenant.
    public async Task<User?> UpdatePreferencesAsync(long userId, string? theme, string? locale, CancellationToken ct = default)
    {
        var user = await _db.Users.SingleOrDefaultAsync(u => u.Id == userId, ct);
        if (user == null)
        {
            return null;
        }

        user.Theme = theme;
        user.Locale = locale;
        await _db.SaveChangesAsync(ct);
        return user;
    }
}
