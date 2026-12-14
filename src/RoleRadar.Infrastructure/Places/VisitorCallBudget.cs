using Microsoft.Extensions.Options;
using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Infrastructure.Places;

/// <summary>
/// How many calls to postcodes.io visitors' lookups may make each minute, across the whole app
/// (<see cref="RoleRadarOptions.VisitorLookupsPerMinute"/>), so typed-in names can't become unlimited outgoing calls.
/// Only real calls take from it: answers found locally (the cache, stored places, the shipped files) are free.
/// </summary>
public sealed class VisitorCallBudget(TimeProvider clock, IOptions<RoleRadarOptions> options)
{
    private readonly Lock _sync = new();
    private DateTimeOffset _windowStart = DateTimeOffset.MinValue;
    private int _used;

    /// <summary>Takes one call from this minute's allowance; false when it's used up.</summary>
    public bool TryTake()
    {
        lock (_sync)
        {
            var now = clock.GetUtcNow();
            if (now - _windowStart >= TimeSpan.FromMinutes(1)) (_windowStart, _used) = (now, 0);
            if (_used >= options.Value.VisitorLookupsPerMinute) return false;
            _used++;
            return true;
        }
    }
}
