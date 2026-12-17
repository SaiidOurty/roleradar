using RoleRadar.Core;

namespace RoleRadar.Infrastructure.Sources;

/// <summary>Which job boards' stored adverts count, decided in one place.</summary>
public static class JobBoards
{
    /// <summary>
    /// The boards switched on: configured (an API key set), whether or not their last poll worked. A failed or partial
    /// poll never takes a board's adverts out; switching a board off does, at once rather than as its adverts age out.
    /// </summary>
    public static IReadOnlySet<JobSource> Configured(IEnumerable<IJobSource> sources) =>
        sources.Where(s => s.IsConfigured).Select(s => s.Source).ToHashSet();
}
