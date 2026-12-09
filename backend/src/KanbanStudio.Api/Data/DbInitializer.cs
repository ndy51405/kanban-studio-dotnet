using System.Text.Json;
using KanbanStudio.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace KanbanStudio.Api.Data;

public static class DbInitializer
{
    public const string DefaultUsername = "user";
    public const string InitialPasswordKey = "INITIAL_ADMIN_PASSWORD";
    private const string DevelopmentPassword = "password";

    // Arbitrary fixed key so only one instance initializes the database at a time.
    private const string InitLockKey = "727100001";

    /// <summary>
    /// Picks the default user's initial password: <c>INITIAL_ADMIN_PASSWORD</c> when set,
    /// otherwise <c>password</c> in Development only. Outside Development a missing value stops startup.
    /// </summary>
    public static string ResolveInitialPassword(IConfiguration configuration, IHostEnvironment environment)
    {
        var configured = configuration[InitialPasswordKey];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured;
        }

        if (environment.IsDevelopment())
        {
            return DevelopmentPassword;
        }

        throw new InvalidOperationException(
            $"{InitialPasswordKey} must be set outside Development.");
    }

    /// <summary>
    /// Creates the schema if the database is empty (no migrations yet) and seeds the default user and board.
    /// On PostgreSQL an advisory lock keeps instances that start together from initializing at the same time.
    /// </summary>
    public static async Task InitializeAsync(KanbanDbContext db, string initialPassword, CancellationToken ct = default)
    {
        var isPostgres = db.Database.IsNpgsql();
        if (isPostgres)
        {
            // Keep one connection open so the session-level lock and the work below share it.
            await db.Database.OpenConnectionAsync(ct);
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_lock(" + InitLockKey + ")", ct);
        }

        try
        {
            await db.Database.EnsureCreatedAsync(ct);

            var user = await db.Users.Include(u => u.Board)
                .SingleOrDefaultAsync(u => u.Username == DefaultUsername, ct);

            if (user == null)
            {
                user = new User
                {
                    Username = DefaultUsername,
                    PasswordHash = PasswordHasher.Hash(initialPassword),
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
        finally
        {
            if (isPostgres)
            {
                await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_unlock(" + InitLockKey + ")", CancellationToken.None);
                await db.Database.CloseConnectionAsync();
            }
        }
    }
}
