namespace RoleRadar.Core;

/// <summary>The rows of a role comparison, in the order they're shown (F3, #33).</summary>
public enum CompareRow
{
    Salary, Places, Distance, WorkPattern, Contract, Seniority, Stack, Advertisers, Score, Agencies, FirstAdvertised, LastSeen, Adverts,
}

/// <summary>One column: the key asked for, and its role, or null when it's gone or unknown ("no longer listed").</summary>
public sealed record CompareColumn(string Key, RoleView? Role)
{
    public bool Missing => Role is null;
}

/// <summary>
/// Roles side by side (F3, #33), built here once so the page only renders it. Differences are marked where they mean
/// something: the highest pay, only between figures of the same period and basis (an advertised salary is never
/// ranked against an estimate or a day rate); the best signal score; the skills every role lists. Nothing is marked
/// when the roles are equal or only one is there.
/// </summary>
/// <param name="HighestPay">Keys of the roles with the highest pay of their kind.</param>
/// <param name="HighestScore">Keys of the roles with the best signal score.</param>
/// <param name="SharedSkills">Skills every listed role shows (<see cref="SkillsOf"/>).</param>
/// <param name="Distances">How far each role is from the visitor's place, by role key, when one was given.</param>
public sealed record RoleComparison(
    IReadOnlyList<CompareColumn> Columns,
    IReadOnlySet<string> HighestPay,
    IReadOnlySet<string> HighestScore,
    IReadOnlySet<string> SharedSkills,
    IReadOnlyDictionary<string, RoleDistance> Distances)
{
    public const int MaxRoles = 4;
    public const string Separator = ",";

    public int Present => Columns.Count(c => !c.Missing);

    /// <summary>The rows to show: every row, with distance only when a place was given.</summary>
    public IReadOnlyList<CompareRow> Rows => Enum.GetValues<CompareRow>().Where(r => r != CompareRow.Distance || Distances.Count > 0).ToList();

    /// <summary>The <c>roles</c> query value as keys: trimmed, blanks and repeats dropped, at most <see cref="MaxRoles"/>.</summary>
    public static IReadOnlyList<string> Keys(string? roles) =>
        (roles ?? "").Split(Separator, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.Ordinal).Take(MaxRoles).ToList();

    /// <param name="find">Finds a role by key, old keys included (<see cref="MarketSnapshot.Find"/>).</param>
    public static RoleComparison Of(IReadOnlyList<string> keys, Func<string, RoleView?> find, IReadOnlyDictionary<string, RoleDistance>? distances = null)
    {
        var columns = new List<CompareColumn>();
        foreach (var key in keys.Distinct(StringComparer.Ordinal).Take(MaxRoles))
        {
            var role = find(key);
            if (role is not null && columns.Any(c => c.Role?.Cluster.Key == role.Cluster.Key)) continue;   // two keys, one role
            columns.Add(new(key, role));
        }
        var roles = columns.Select(c => c.Role).OfType<RoleView>().ToList();
        return new(columns, HighestPayOf(roles), Best(roles, r => r.Signal.Score), SharedSkillsOf(roles),
            distances ?? new Dictionary<string, RoleDistance>());
    }

    private static HashSet<string> HighestPayOf(IReadOnlyList<RoleView> roles)
    {
        var marked = new HashSet<string>(StringComparer.Ordinal);
        var paid = roles.Select(r => (Role: r, Pay: SalaryFigure.Of(r))).Where(x => x.Pay is not null);
        foreach (var kind in paid.GroupBy(x => (x.Pay!.Period, Estimated: x.Pay.Basis == PayBasis.Estimated)))
            marked.UnionWith(Best(kind.Select(x => x.Role).ToList(), r => (SalaryFigure.Of(r)!.Min + SalaryFigure.Of(r)!.Max) / 2));
        return marked;
    }

    /// <summary>Keys of the roles with the top value, when there are at least two roles and they differ.</summary>
    private static HashSet<string> Best<T>(IReadOnlyList<RoleView> roles, Func<RoleView, T> value) where T : IComparable<T>
    {
        if (roles.Count < 2) return [];
        var values = roles.Select(r => (r.Cluster.Key, Value: value(r))).ToList();
        var top = values.Max(v => v.Value)!;
        return values.All(v => v.Value.CompareTo(top) == 0) ? [] : values.Where(v => v.Value.CompareTo(top) == 0).Select(v => v.Key).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The skills the Skills row shows for a role: its adverts' essential skills, else its title's (round 4, PR 04).</summary>
    public static CompareSkills SkillsOf(RoleView role) =>
        SkillNeeds.For(role.Cluster).Essential is { Count: > 0 } essential ? new(essential, FromTitle: false) : new(role.Stack ?? [], FromTitle: true);

    private static HashSet<string> SharedSkillsOf(IReadOnlyList<RoleView> roles) =>
        roles.Count < 2 ? [] : roles.Select(r => (IEnumerable<string>)SkillsOf(r).Skills).Aggregate((a, b) => a.Intersect(b, StringComparer.OrdinalIgnoreCase)).ToHashSet(StringComparer.OrdinalIgnoreCase);
}
