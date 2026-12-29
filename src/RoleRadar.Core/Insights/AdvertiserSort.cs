namespace RoleRadar.Core;

/// <summary>What an advertisers list can be ordered by.</summary>
public enum AdvertiserOrder { Adverts, Name, Type, Roles, RepostRate, SharedRate, HiddenSalary, Score }

/// <summary>Orders advertiser report cards. Ties fall back to most adverts, then name, so the order never jumps about.</summary>
public static class AdvertiserSort
{
    /// <summary>The direction an order starts in: A to Z for text, biggest first for numbers.</summary>
    public static bool DescendingByDefault(AdvertiserOrder order) => order is not (AdvertiserOrder.Name or AdvertiserOrder.Type);

    public static IReadOnlyList<AdvertiserReport> Apply(IEnumerable<AdvertiserReport> reports, AdvertiserOrder order, bool descending)
    {
        var sorted = order switch
        {
            AdvertiserOrder.Name => By(reports, a => a.Name, descending, StringComparer.InvariantCultureIgnoreCase),
            AdvertiserOrder.Type => By(reports, a => TypeRank(a.Kind), descending),
            AdvertiserOrder.Roles => By(reports, a => a.Roles, descending),
            AdvertiserOrder.RepostRate => By(reports, a => a.RepostRate, descending),
            AdvertiserOrder.SharedRate => By(reports, a => a.SharedRate, descending),
            AdvertiserOrder.HiddenSalary => By(reports, a => a.HiddenSalaryShare, descending),
            AdvertiserOrder.Score => By(reports, a => a.AverageScore, descending),
            _ => By(reports, a => a.Adverts, descending),
        };
        return sorted
            .ThenByDescending(a => a.Adverts)
            .ThenBy(a => a.Name, StringComparer.InvariantCultureIgnoreCase)
            .ToList();
    }

    /// <summary>By the label the Type column shows (round 4, PR 12), A to Z: agency, direct employer, job board, training provider, unknown.</summary>
    private static int TypeRank(AdvertiserKind kind) => kind switch
    {
        AdvertiserKind.Agency => 0,
        AdvertiserKind.DirectEmployer => 1,
        AdvertiserKind.JobBoard => 2,
        AdvertiserKind.TrainingOrUnclear => 3,
        _ => 4,
    };

    private static IOrderedEnumerable<AdvertiserReport> By<T>(IEnumerable<AdvertiserReport> reports, Func<AdvertiserReport, T> key,
        bool descending, IComparer<T>? comparer = null) =>
        descending ? reports.OrderByDescending(key, comparer) : reports.OrderBy(key, comparer);
}
