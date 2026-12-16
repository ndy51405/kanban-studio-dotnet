namespace KanbanStudio.Api.Auth;

/// <summary>
/// How many Guests one client IP may create per UTC day (docs/adr/0005). Counted in memory, so each instance keeps
/// its own count and a restart forgets it: a brake on sign-up spam, not an exact quota.
/// </summary>
public class GuestAllowance
{
    public const string ConfigKey = "RateLimiting:GuestsPerIpPerDay";

    private readonly int _perDay;
    private readonly TimeProvider _time;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, int> _counts = [];
    private DateOnly _day;

    public GuestAllowance(IConfiguration configuration, TimeProvider time)
    {
        _perDay = configuration.GetValue(ConfigKey, 20);
        _time = time;
    }

    /// <summary>Counts one Guest for <paramref name="ip"/>; false, and nothing counted, once today's limit is reached.</summary>
    public bool TryTake(string ip)
    {
        var today = DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);
        lock (_lock)
        {
            if (today != _day)
            {
                _counts.Clear(); // only today's counts matter, so the map never outgrows one day of clients
                _day = today;
            }

            var used = _counts.GetValueOrDefault(ip);
            if (used >= _perDay)
            {
                return false;
            }
            _counts[ip] = used + 1;
            return true;
        }
    }
}
