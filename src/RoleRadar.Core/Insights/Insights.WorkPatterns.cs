namespace RoleRadar.Core;

/// <summary>
/// How a set of roles is worked, from what the adverts say. Roles that don't state a pattern are counted in
/// <see cref="Roles"/> but left out of <see cref="Modes"/> rather than guessed.
/// </summary>
/// <param name="Modes">Remote, hybrid and office, in that order, each with how many roles state it.</param>
/// <param name="MedianOfficeDays">Median days a week in the office across hybrid roles that say; null when none do.</param>
public sealed record WorkPatternSummary(
    int Roles,
    IReadOnlyList<(WorkMode Mode, int Roles)> Modes,
    int? MedianOfficeDays,
    int Contracts,
    int OutsideIr35,
    int InsideIr35)
{
    /// <summary>Roles that state remote, hybrid or office working.</summary>
    public int Stated => Modes.Sum(m => m.Roles);

    public int Ir35NotStated => Contracts - OutsideIr35 - InsideIr35;
}

public static partial class Insights
{
    private static readonly WorkMode[] ModeOrder = [WorkMode.Remote, WorkMode.Hybrid, WorkMode.Office];

    public static WorkPatternSummary WorkPatterns(IReadOnlyList<RoleView> roles)
    {
        var arrangements = roles.Select(r => r.Cluster.Arrangement).ToList();
        var days = arrangements.Select(a => a.OfficeDays).OfType<int>().Order().ToList();
        var contracts = arrangements.Where(a => a.Contract).ToList();
        return new WorkPatternSummary(
            roles.Count,
            ModeOrder.Select(m => (m, arrangements.Count(a => a.Mode == m))).ToList(),
            days.Count == 0 ? null : days[days.Count / 2],
            contracts.Count,
            contracts.Count(a => a.Ir35 == Ir35.Outside),
            contracts.Count(a => a.Ir35 == Ir35.Inside));
    }
}
