using KanbanStudio.Api.Data.Entities;

namespace KanbanStudio.Api.Data;

public static class TenantProvisioning
{
    /// <summary>
    /// Adds a new tenant with its first user and a board seeded with the sample data in <paramref name="locale"/>
    /// (English when it is missing or unknown). The caller saves the changes.
    /// </summary>
    public static User AddTenantWithOwner(
        KanbanDbContext db, string username, string passwordHash, string? locale = null, bool isGuest = false)
    {
        var now = DateTimeOffset.UtcNow;
        var tenant = new Tenant
        {
            Name = $"{username}'s workspace",
            CreatedAt = now,
        };
        var board = new Board { Tenant = tenant };
        var user = new User
        {
            Username = username,
            PasswordHash = passwordHash,
            IsGuest = isGuest,
            CreatedAt = now,
            Tenant = tenant,
        };

        db.Tenants.Add(tenant);
        db.Users.Add(user);
        db.Boards.Add(board);
        BoardWriter.Write(db, board, BoardSeed.Create(locale), now);
        return user;
    }
}
