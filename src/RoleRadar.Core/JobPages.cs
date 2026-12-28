using System.Globalization;

namespace RoleRadar.Core;

/// <summary>
/// Pages for a job type (/jobs/dotnet, round 4, PR 07a), a town (/jobs/in/peterborough, PR 07b) and a type in a town
/// (/jobs/dotnet/in/london, PR 07c): their addresses, titles
/// and descriptions, and when search engines are offered them. A page with fewer than <see cref="MinimumRoles"/> live roles
/// still works, but is marked noindex and kept out of the sitemap. A page changes side only after <see cref="SettleDays"/>
/// days in a row on the other side of the line, so one hovering around 10 roles doesn't flicker in and out of results.
/// </summary>
public static class JobPages
{
    public const int MinimumRoles = 10;
    public const int SettleDays = 14;

    /// <summary>How many days of stored history the rule reads: enough to settle, with room to spare.</summary>
    public const int HistoryDays = 120;

    /// <summary>A town page links to other towns this close (centre to centre), and to roles within <see cref="NearMiles"/>.</summary>
    public const double NearbyTownMiles = 50;
    public const int NearMiles = 25;

    public const string Root = "/jobs";

    public static string TypePath(string categoryKey) => $"{Root}/{Uri.EscapeDataString(categoryKey)}";

    public static string TownPath(string townSlug) => $"{Root}/in/{Uri.EscapeDataString(townSlug)}";

    public static string TypeTownPath(string categoryKey, string townSlug) => $"{TypePath(categoryKey)}/in/{Uri.EscapeDataString(townSlug)}";

    /// <summary>How a type in a town is named in the index rule's sets: "dotnet/london".</summary>
    public static string TypeTownKey(string categoryKey, string townSlug) => $"{categoryKey}/{townSlug}";

    /// <summary>
    /// Whether a page is offered to search engines, given its live roles day by day, oldest first. It starts where
    /// <paramref name="startIndexed"/> says, or, when that is null, where the first day puts it; after that it changes only
    /// once <see cref="SettleDays"/> days running are on the other side.
    /// </summary>
    public static bool IsIndexed(IEnumerable<int> dailyRoles, bool? startIndexed = null)
    {
        var indexed = startIndexed;
        var against = 0;
        foreach (var roles in dailyRoles)
        {
            var enough = roles >= MinimumRoles;
            if (indexed is null) indexed = enough;
            else if (enough == indexed) against = 0;
            else if (++against >= SettleDays) (indexed, against) = (enough, 0);
        }
        return indexed ?? false;
    }

    /// <summary>
    /// The keys whose page is indexed, from stored day rows. Every day that has any row is a recorded day, and a key with no
    /// row on a recorded day had no live roles then (the history keeps no row for none).
    /// </summary>
    public static IReadOnlySet<string> Indexed(IEnumerable<(DateOnly Day, string Key, int Roles)> rows, bool? startIndexed = null)
    {
        var list = rows.ToList();
        var days = list.Select(r => r.Day).Distinct().Order().ToList();
        return list.GroupBy(r => r.Key, StringComparer.Ordinal)
            .Where(g =>
            {
                var byDay = g.ToDictionary(r => r.Day, r => r.Roles);
                return IsIndexed(days.Select(d => byDay.GetValueOrDefault(d)), startIndexed);
            })
            .Select(g => g.Key)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The category keys whose /jobs page is indexed, from the stored day rows of every category.</summary>
    public static IReadOnlySet<string> IndexedTypes(IEnumerable<MarketDay> days) =>
        Indexed(days.Where(d => d.Category != MarketDay.AllCategories).Select(d => (d.Day, d.Category, d.LiveRoles)));

    /// <summary>
    /// The town slugs whose /jobs/in page is indexed. Towns start out of the index: there was no town history before the
    /// table was added, so each needs <see cref="SettleDays"/> recorded days at <see cref="MinimumRoles"/> or more first.
    /// </summary>
    public static IReadOnlySet<string> IndexedTowns(IEnumerable<TownDay> days) =>
        Indexed(days.Select(d => (d.Day, d.Town, d.LiveRoles)), startIndexed: false);

    /// <summary>The type-in-town keys (<see cref="TypeTownKey"/>) whose page is indexed; like towns, they start out.</summary>
    public static IReadOnlySet<string> IndexedTypeTowns(IEnumerable<TypeTownDay> days) =>
        Indexed(days.Select(d => (d.Day, TypeTownKey(d.Category, d.Town), d.LiveRoles)), startIndexed: false);

    /// <summary>The towns with live roles of a type, with how many, most first.</summary>
    public static IReadOnlyList<(JobTown Town, int Roles)> TownsFor(JobCategory category, JobTownMap towns,
        IReadOnlyDictionary<string, IReadOnlyList<RoleView>> byTown) =>
        towns.Towns.Select(t => (Town: t, Roles: byTown.GetValueOrDefault(t.Slug)?.Count(r => r.Cluster.Category == category.Key) ?? 0))
            .Where(x => x.Roles > 0)
            .OrderByDescending(x => x.Roles).ThenBy(x => x.Town.Name, StringComparer.Ordinal)
            .ToList();

    /// <summary>The other job types with live roles, biggest first, for a page's links to related types.</summary>
    public static IReadOnlyList<(JobCategory Category, int Roles)> Related(MarketSnapshot snapshot, JobCategory category) =>
        TypesAmong(snapshot.LiveRoles).Where(x => x.Category.Key != category.Key).ToList();

    /// <summary>The job types among some roles, with how many of the roles each has, biggest first.</summary>
    public static IReadOnlyList<(JobCategory Category, int Roles)> TypesAmong(IEnumerable<RoleView> roles) =>
        roles.GroupBy(r => r.Cluster.Category, StringComparer.Ordinal)
            .Select(g => (Category: Categories.Find(g.Key), Roles: g.Count()))
            .Where(x => x.Category is not null)
            .Select(x => (x.Category!, x.Roles))
            .OrderByDescending(x => x.Roles)
            .ToList();

    /// <summary>"{name} jobs in the UK · Role Radar".</summary>
    public static string TypeTitle(JobCategory category) => TitleText.WithBrand($"{category.Name} jobs in the UK");

    /// <summary>"Tech jobs in {town} · Role Radar".</summary>
    public static string TownTitle(JobTown town) => TitleText.WithBrand($"Tech jobs in {town.Name}");

    /// <summary>"{name} jobs in {town} · Role Radar".</summary>
    public static string TypeTownTitle(JobCategory category, JobTown town) => TitleText.WithBrand($"{category.Name} jobs in {town.Name}");

    /// <summary>"{N} live {name} roles in {town} from {A} adverts, duplicates merged. …", as <see cref="TypeDescription"/>.</summary>
    public static string TypeTownDescription(JobCategory category, JobTown town, int roles, int adverts, PaySummary pay, double hiddenPayShare) =>
        Description($"{roles} live {category.Name} {Roles(roles)} in {town.Name}", adverts, pay, hiddenPayShare);

    /// <summary>"{N} live UK {name} roles from {A} adverts, duplicates merged. Median advertised pay £X (n roles); Y% hide pay."</summary>
    public static string TypeDescription(JobCategory category, int roles, int adverts, PaySummary pay, double hiddenPayShare) =>
        Description($"{roles} live UK {category.Name} {Roles(roles)}", adverts, pay, hiddenPayShare);

    /// <summary>"{N} live tech roles in {town} from {A} adverts, duplicates merged. …", as <see cref="TypeDescription"/>.</summary>
    public static string TownDescription(JobTown town, int roles, int adverts, PaySummary pay, double hiddenPayShare) =>
        Description($"{roles} live tech {Roles(roles)} in {town.Name}", adverts, pay, hiddenPayShare);

    /// <summary>The pay sentence is left out when too few roles state pay to give a median, and the share with no roles.</summary>
    private static string Description(string roles, int adverts, PaySummary pay, double hiddenPayShare)
    {
        if (adverts == 0) return PageDescription.Fit($"{roles} right now.", "Role Radar reads UK tech adverts every few hours, merges duplicates and flags ghost jobs.");
        var text = string.Create(CultureInfo.InvariantCulture, $"{roles} from {adverts} adverts, duplicates merged.");
        if (pay.Median is { } median)
            text += string.Create(CultureInfo.InvariantCulture, $" Median advertised pay £{median:N0} ({pay.Roles} roles);");
        text += string.Create(CultureInfo.InvariantCulture, $" {Math.Round(hiddenPayShare * 100):0}% hide pay.");
        return PageDescription.Fit(text, "Signal scores and every advert on Role Radar.");
    }

    private static string Roles(int n) => n == 1 ? "role" : "roles";
}
