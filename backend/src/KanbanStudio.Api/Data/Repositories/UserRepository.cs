using System.Security.Cryptography;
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

    private const string GuestNameAlphabet = "abcdefghijklmnopqrstuvwxyz0123456789";
    private const int GuestNameAttempts = 5;

    public async Task<User> CreateGuestAsync(string? locale, CancellationToken ct = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            if (attempt > GuestNameAttempts)
            {
                throw new InvalidOperationException("Could not find a free guest name.");
            }

            var username = "guest-" + RandomNumberGenerator.GetString(GuestNameAlphabet, 8);
            if (await _db.Users.IgnoreQueryFilters().AnyAsync(u => u.Username == username, ct))
            {
                continue; // 36^8 names make this rare; drawing again is enough
            }

            var user = TenantProvisioning.AddTenantWithOwner(_db, username, passwordHash: string.Empty, locale, isGuest: true);
            try
            {
                await _db.SaveChangesAsync(ct);
                return user;
            }
            catch (DbUpdateException ex) when (
                attempt < GuestNameAttempts && ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // Someone took the name between the check and the insert: draw again.
                _db.ChangeTracker.Clear();
            }
        }
    }

    // The tenant query filter applies, so a token can only upgrade the Guest of its own tenant.
    public async Task<GuestUpgradeResult> UpgradeGuestAsync(long userId, string username, string passwordHash, CancellationToken ct = default)
    {
        var user = await _db.Users.Include(u => u.Tenant).SingleOrDefaultAsync(u => u.Id == userId, ct);
        if (user == null)
        {
            return new GuestUpgradeResult(GuestUpgradeOutcome.NotFound);
        }
        if (!user.IsGuest)
        {
            return new GuestUpgradeResult(GuestUpgradeOutcome.NotAGuest);
        }
        if (await _db.Users.IgnoreQueryFilters().AnyAsync(u => u.Username == username && u.Id != userId, ct))
        {
            return new GuestUpgradeResult(GuestUpgradeOutcome.UsernameTaken);
        }

        user.Username = username;
        user.PasswordHash = passwordHash;
        user.IsGuest = false;
        user.Tenant.Name = $"{username}'s workspace";
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            _db.ChangeTracker.Clear();
            return new GuestUpgradeResult(GuestUpgradeOutcome.UsernameTaken);
        }
        return new GuestUpgradeResult(GuestUpgradeOutcome.Upgraded, user);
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
