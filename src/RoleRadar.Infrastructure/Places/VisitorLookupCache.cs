using Microsoft.Extensions.Caching.Memory;
using RoleRadar.Core;

namespace RoleRadar.Infrastructure.Places;

/// <summary>
/// Visitors' successful lookups, kept in memory so the same place isn't looked up again: at most
/// <see cref="MaxEntries"/> (a new entry past the limit is simply not kept), each for <see cref="KeepFor"/>.
/// "Not found" answers from postcodes.io are kept apart and only for <see cref="KeepMissingFor"/> (#63), so repeating a
/// made-up name costs one call, yet a place postcodes.io adds is seen soon. Failures and choices are never kept, so a
/// service that comes back is seen at once.
/// </summary>
public sealed class VisitorLookupCache(TimeProvider clock) : IDisposable
{
    public const int MaxEntries = 2000;
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(7);
    public static readonly TimeSpan KeepMissingFor = TimeSpan.FromMinutes(10);

    public VisitorLookupCache() : this(TimeProvider.System) { }

    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = MaxEntries });
    private readonly MemoryCache _missing = new(new MemoryCacheOptions { SizeLimit = MaxEntries });

    /// <summary>A "not found" postcodes.io gave for this key less than <see cref="KeepMissingFor"/> ago.</summary>
    public bool TryGetMissing(string key, out VisitorLookup lookup)
    {
        if (_missing.TryGetValue(key, out (VisitorLookup Lookup, DateTimeOffset Until) kept) && clock.GetUtcNow() < kept.Until)
        {
            lookup = kept.Lookup;
            return true;
        }
        lookup = null!;
        return false;
    }

    public void SetMissing(string key, VisitorLookup lookup) =>
        _missing.Set(key, (lookup, clock.GetUtcNow() + KeepMissingFor), new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = KeepMissingFor });

    public bool TryGet(string key, out VisitorLocation location) => _cache.TryGetValue(key, out location!);

    public void Set(string key, VisitorLocation location) =>
        _cache.Set(key, location, new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = KeepFor });

    public int Count => _cache.Count;


    public void Dispose()
    {
        _cache.Dispose();
        _missing.Dispose();
    }
}
