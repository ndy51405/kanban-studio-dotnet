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
    /// Applies pending EF Core migrations (creating the database if needed) and seeds the default user and board.
    /// An advisory lock keeps instances that start together from initializing at the same time.
    /// </summary>
    public static async Task InitializeAsync(KanbanDbContext db, string initialPassword, CancellationToken ct = default)
    {
        // Migrate first: it creates the database when missing, and the lock below needs a database to connect to.
        await db.Database.MigrateAsync(ct);

        // Keep one connection open so the session-level lock and the work below share it.
        await db.Database.OpenConnectionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_lock(" + InitLockKey + ")", ct);

        try
        {
            // Startup has no tenant, so look across all of them.
            var exists = await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Username == DefaultUsername, ct);
            if (!exists)
            {
                TenantProvisioning.AddTenantWithOwner(db, DefaultUsername, PasswordHasher.Hash(initialPassword));
                await db.SaveChangesAsync(ct);
            }
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_unlock(" + InitLockKey + ")", CancellationToken.None);
            await db.Database.CloseConnectionAsync();
        }
    }
}
