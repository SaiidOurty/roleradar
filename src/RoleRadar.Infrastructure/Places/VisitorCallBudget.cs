using Microsoft.Extensions.Options;
using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Infrastructure.Places;

/// <summary>
/// How many calls to postcodes.io visitors' lookups may make each minute, across the whole app
/// (<see cref="RoleRadarOptions.VisitorLookupsPerMinute"/>), so typed-in names can't become unlimited outgoing calls.
/// Only real calls take from it: answers found locally (the cache, stored places, the shipped files) are free. Each
/// visitor also has a smaller allowance of their own (<see cref="RoleRadarOptions.VisitorLookupsPerVisitorPerMinute"/>, #63),
/// so one client can't use up everyone's.
/// </summary>
public sealed class VisitorCallBudget(TimeProvider clock, IOptions<RoleRadarOptions> options)
{
    private readonly Lock _sync = new();
    private DateTimeOffset _windowStart = DateTimeOffset.MinValue;
    private int _used;
    private readonly Dictionary<string, (DateTimeOffset Start, int Used)> _visitors = new(StringComparer.Ordinal);
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    /// <summary>Takes one call from this minute's allowance, and from the visitor's when one is named; false when either is used up.</summary>
    public bool TryTake(string? visitor = null)
    {
        lock (_sync)
        {
            var now = clock.GetUtcNow();
            if (now - _windowStart >= Window) (_windowStart, _used) = (now, 0);
            var own = (Start: now, Used: 0);
            if (visitor is not null && _visitors.TryGetValue(visitor, out var kept) && now - kept.Start < Window) own = kept;
            if (visitor is not null && own.Used >= options.Value.VisitorLookupsPerVisitorPerMinute) return false;
            if (_used >= options.Value.VisitorLookupsPerMinute) return false;
            _used++;
            if (visitor is not null)
            {
                if (_visitors.Count >= MaxVisitors) Forget(now);
                _visitors[visitor] = (own.Start, own.Used + 1);
            }
            return true;
        }
    }

    /// <summary>At most this many visitors' windows are remembered; finished ones are dropped first.</summary>
    private const int MaxVisitors = 10_000;

    private void Forget(DateTimeOffset now)
    {
        foreach (var key in _visitors.Where(v => now - v.Value.Start >= Window).Select(v => v.Key).ToList()) _visitors.Remove(key);
        if (_visitors.Count >= MaxVisitors) _visitors.Clear();   // a flood of new visitors: start afresh rather than grow
    }
}
