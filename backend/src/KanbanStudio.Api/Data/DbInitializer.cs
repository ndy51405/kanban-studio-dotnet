using System.Text.Json;
using KanbanStudio.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace KanbanStudio.Api.Data;

public static class DbInitializer
{
    public const string DefaultUsername = "user";
    private const string DefaultPassword = "password";

    /// <summary>
    /// Creates the schema if the database is empty (no migrations yet) and seeds the default user and board.
    /// </summary>
    public static async Task InitializeAsync(KanbanDbContext db, CancellationToken ct = default)
    {
        await db.Database.EnsureCreatedAsync(ct);

        var user = await db.Users.Include(u => u.Board)
            .SingleOrDefaultAsync(u => u.Username == DefaultUsername, ct);

        if (user == null)
        {
            user = new User
            {
                Username = DefaultUsername,
                PasswordHash = PasswordHasher.Hash(DefaultPassword),
                CreatedAt = DateTimeOffset.UtcNow
            };
            db.Users.Add(user);
        }

        if (user.Board == null)
        {
            user.Board = new Board
            {
                BoardJson = JsonSerializer.Serialize(BoardSeed.Create()),
                UpdatedAt = DateTimeOffset.UtcNow
            };
        }

        await db.SaveChangesAsync(ct);
    }
}
