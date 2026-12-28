using System.Runtime.CompilerServices;
using RoleRadar.Core;

namespace RoleRadar.Web;

/// <summary>
/// Each town's live roles (<see cref="JobTownMap.RolesByTown"/>), worked out once per snapshot and reused by every
/// /jobs/in page until the next one (round 4, PR 07b), as <see cref="InsightsReports"/> does for the insights.
/// </summary>
public sealed class JobTownRoles(JobTownMap towns)
{
    private readonly ConditionalWeakTable<MarketSnapshot, IReadOnlyDictionary<string, IReadOnlyList<RoleView>>> _byTown = new();

    public IReadOnlyDictionary<string, IReadOnlyList<RoleView>> Get(MarketSnapshot snapshot) =>
        _byTown.GetValue(snapshot, s => towns.RolesByTown(s.LiveRoles, s.PointOf));
}
