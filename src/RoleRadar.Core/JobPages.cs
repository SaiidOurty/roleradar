using System.Globalization;

namespace RoleRadar.Core;

/// <summary>
/// Pages for one job type, such as /jobs/dotnet (round 4, PR 07a): what they are called and when search engines are
/// offered them. A page with fewer than <see cref="MinimumRoles"/> live roles still works, but is marked noindex and kept
/// out of the sitemap. A page changes side only after <see cref="SettleDays"/> days in a row on the other side of the
/// line, so a type hovering around 10 roles doesn't flicker in and out of search results.
/// </summary>
public static class JobPages
{
    public const int MinimumRoles = 10;
    public const int SettleDays = 14;

    /// <summary>How many days of stored history the rule reads: enough to settle, with room to spare.</summary>
    public const int HistoryDays = 120;

    public const string Root = "/jobs";

    public static string TypePath(string categoryKey) => $"{Root}/{Uri.EscapeDataString(categoryKey)}";

    /// <summary>
    /// Whether a page is offered to search engines, given its live roles day by day, oldest first. The first day sets
    /// where it starts; after that it changes only once <see cref="SettleDays"/> days running are on the other side.
    /// Days with no stored count are skipped rather than read as zero.
    /// </summary>
    public static bool IsIndexed(IEnumerable<int> dailyRoles)
    {
        bool? indexed = null;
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

    /// <summary>The category keys whose /jobs page is indexed, from the stored day rows of every category.</summary>
    public static IReadOnlySet<string> IndexedTypes(IEnumerable<MarketDay> days) =>
        days.Where(d => d.Category != MarketDay.AllCategories)
            .GroupBy(d => d.Category, StringComparer.Ordinal)
            .Where(g => IsIndexed(g.OrderBy(d => d.Day).Select(d => d.LiveRoles)))
            .Select(g => g.Key)
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>The other job types with live roles, biggest first, for a page's links to related types.</summary>
    public static IReadOnlyList<(JobCategory Category, int Roles)> Related(MarketSnapshot snapshot, JobCategory category) =>
        Categories.All.Where(c => c.Key != category.Key)
            .Select(c => (Category: c, Roles: snapshot.LiveRolesIn(c.Key).Count()))
            .Where(x => x.Roles > 0)
            .OrderByDescending(x => x.Roles)
            .ToList();

    /// <summary>"{name} jobs in the UK · Role Radar".</summary>
    public static string TypeTitle(JobCategory category) => TitleText.WithBrand($"{category.Name} jobs in the UK");

    /// <summary>
    /// "{N} live UK {name} roles from {A} adverts, duplicates merged. Median advertised pay £X (n roles); Y% hide pay."
    /// The pay sentence is left out when too few roles state pay to give a median.
    /// </summary>
    public static string TypeDescription(JobCategory category, int roles, int adverts, PaySummary pay, double hiddenPayShare)
    {
        var text = string.Create(CultureInfo.InvariantCulture,
            $"{roles} live UK {category.Name} {(roles == 1 ? "role" : "roles")} from {adverts} adverts, duplicates merged.");
        if (pay.Median is { } median)
            text += string.Create(CultureInfo.InvariantCulture, $" Median advertised pay £{median:N0} ({pay.Roles} roles);");
        text += string.Create(CultureInfo.InvariantCulture, $" {Math.Round(hiddenPayShare * 100):0}% hide pay.");
        return PageDescription.Fit(text, "Signal scores and every advert on Role Radar.");
    }
}
