using Microsoft.Extensions.Caching.Memory;
using RoleRadar.Core;

namespace RoleRadar.Infrastructure.Places;

/// <summary>
/// Visitors' successful lookups, kept in memory so the same place isn't looked up again: at most
/// <see cref="MaxEntries"/> (a new entry past the limit is simply not kept), each for <see cref="KeepFor"/>. Failures, choices and "not found" are never kept, so a
/// service that comes back, or a place added to the files, is seen at once.
/// </summary>
public sealed class VisitorLookupCache : IDisposable
{
    public const int MaxEntries = 2000;
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(7);

    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = MaxEntries });

    public bool TryGet(string key, out VisitorLocation location) => _cache.TryGetValue(key, out location!);

    public void Set(string key, VisitorLocation location) =>
        _cache.Set(key, location, new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = KeepFor });

    public int Count => _cache.Count;


    public void Dispose() => _cache.Dispose();
}
