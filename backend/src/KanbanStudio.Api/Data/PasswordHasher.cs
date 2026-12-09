using System.Security.Cryptography;
using System.Text;

namespace KanbanStudio.Api.Data;

public static class PasswordHasher
{
    public static string Hash(string password, string? salt = null)
    {
        salt ??= Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
        var bytes = Encoding.UTF8.GetBytes($"{salt}:{password}");
        var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        return $"{salt}:{hash}";
    }

    public static bool Verify(string password, string storedHash)
    {
        var parts = storedHash.Split(':', 2);
        if (parts.Length != 2) return false;
        return Hash(password, parts[0]) == storedHash;
    }
}
