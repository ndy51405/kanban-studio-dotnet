using Microsoft.EntityFrameworkCore;

namespace KanbanStudio.Api.Data;

public static class DbInitializer
{
    /// <summary>The account Development seeds, so a fresh local database can be signed in to straight away.</summary>
    public const string DefaultUsername = "user";
    public const string InitialPasswordKey = "INITIAL_ADMIN_PASSWORD";
    private const string DevelopmentPassword = "password";

    // Arbitrary fixed key so only one instance initializes the database at a time.
    private const string InitLockKey = "727100001";

    /// <summary>
    /// The password to seed the default user with, or null to seed no one. Only Development seeds it:
    /// <c>INITIAL_ADMIN_PASSWORD</c> when set, otherwise <c>password</c>. Other environments create no account at
    /// startup; demo accounts there are registered like any other. A <c>user</c> account created by an earlier
    /// version stays as it is.
    /// </summary>
    public static string? ResolveSeedPassword(IConfiguration configuration, IHostEnvironment environment)
    {
        if (!environment.IsDevelopment())
        {
            return null;
        }

        var configured = configuration[InitialPasswordKey];
        return string.IsNullOrWhiteSpace(configured) ? DevelopmentPassword : configured;
    }

    /// <summary>
    /// Applies pending EF Core migrations (creating the database if needed), then seeds the default user and board
    /// when <paramref name="seedPassword"/> is given. An advisory lock keeps instances that start together from
    /// initializing at the same time.
    /// </summary>
    public static async Task InitializeAsync(KanbanDbContext db, string? seedPassword, CancellationToken ct = default)
    {
        // Migrate first: it creates the database when missing, and the lock below needs a database to connect to.
        await db.Database.MigrateAsync(ct);
        if (seedPassword is null)
        {
            return;
        }

        // Keep one connection open so the session-level lock and the work below share it.
        await db.Database.OpenConnectionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_lock(" + InitLockKey + ")", ct);

        try
        {
            // Startup has no tenant, so look across all of them.
            var exists = await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Username == DefaultUsername, ct);
            if (!exists)
            {
                TenantProvisioning.AddTenantWithOwner(db, DefaultUsername, PasswordHasher.Hash(seedPassword));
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
