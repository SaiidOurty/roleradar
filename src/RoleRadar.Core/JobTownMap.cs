using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>
/// The towns that get /jobs/in pages, built from the ONS council districts (round 4, PR 07b), and which town each live role
/// belongs to. A role counts for the town of the district whose centre is nearest each of its located places, once per
/// town. A town is the place itself, not everything within 25 miles: counted by radius, every town near London would show
/// London's roles and the pages would repeat each other. Remote roles, roles with no located place and roles one advertiser
/// lists in many places (<see cref="RoleView.Spread"/>) belong to no town.
/// </summary>
public sealed partial class JobTownMap
{
    /// <summary>ONS codes of the London boroughs and the City start with this; all of them are one London.</summary>
    private const string LondonPrefix = "E09";
    private const string CityOfLondon = "E09000001";

    private readonly IReadOnlyList<(GeoPoint Centre, JobTown Town)> _districts;
    private readonly IReadOnlyDictionary<string, JobTown> _bySlug;

    public JobTownMap(IEnumerable<UkDistrict> districts)
    {
        var list = districts.ToList();
        var london = list.FirstOrDefault(d => d.Code == CityOfLondon) ?? list.FirstOrDefault(d => d.Code.StartsWith(LondonPrefix, StringComparison.Ordinal));
        var londonTown = london is null ? null : new JobTown("london", "London", london.Centre);
        _districts = list
            .Select(d => (d.Centre, Town: d.Code.StartsWith(LondonPrefix, StringComparison.Ordinal) && londonTown is not null
                ? londonTown
                : new JobTown(Slug(TownName(d.Name)), TownName(d.Name), d.Centre)))
            .ToList();
        _bySlug = _districts.Select(d => d.Town).DistinctBy(t => t.Slug).ToDictionary(t => t.Slug, StringComparer.Ordinal);
        Towns = _bySlug.Values.OrderBy(t => t.Name, StringComparer.Ordinal).ToList();
    }

    public IReadOnlyList<JobTown> Towns { get; }

    public JobTown? Find(string? slug) => slug is not null && _bySlug.TryGetValue(slug.ToLowerInvariant(), out var town) ? town : null;

    /// <summary>"Bristol, City of" is Bristol, "City of Edinburgh" Edinburgh, "Glasgow City" Glasgow, "Herefordshire, County of" Herefordshire.</summary>
    public static string TownName(string district)
    {
        var name = Regex.Replace(district, @",\s*(City|County) of$", "", RegexOptions.IgnoreCase);
        name = Regex.Replace(name, @"^City of\s+", "", RegexOptions.IgnoreCase);
        name = Regex.Replace(name, @"\s+City$", "", RegexOptions.IgnoreCase);
        return name.Trim();
    }

    /// <summary>"Milton Keynes" is milton-keynes, "Brighton and Hove" brighton-and-hove, "St. Albans" st-albans.</summary>
    public static string Slug(string name) => NotLetters().Replace(name.ToLowerInvariant().Replace("&", " and "), "-").Trim('-');

    /// <summary>The town of the district nearest a point.</summary>
    public JobTown? TownAt(GeoPoint point) =>
        _districts.Count == 0 ? null : _districts.MinBy(d => GeoDistance.Miles(d.Centre, point)).Town;

    /// <summary>Each town's live roles, in the order given: a role in two towns is in both.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<RoleView>> RolesByTown(IEnumerable<RoleView> liveRoles, Func<string, GeoPoint?> pointOf)
    {
        var byTown = new Dictionary<string, List<RoleView>>(StringComparer.Ordinal);
        foreach (var role in liveRoles)
        {
            if (RoleQuery.IsRemote(role) || role.Spread is not null) continue;
            var towns = role.Cluster.Locations.Select(pointOf).OfType<GeoPoint>().Select(TownAt).OfType<JobTown>()
                .Select(t => t.Slug).Distinct(StringComparer.Ordinal);
            foreach (var slug in towns)
            {
                if (!byTown.TryGetValue(slug, out var roles)) byTown[slug] = roles = [];
                roles.Add(role);
            }
        }
        return byTown.ToDictionary(x => x.Key, x => (IReadOnlyList<RoleView>)x.Value, StringComparer.Ordinal);
    }

    /// <summary>Other towns with live roles whose centres are within <paramref name="miles"/>, nearest first.</summary>
    public IReadOnlyList<(JobTown Town, int Roles, double Miles)> Nearby(JobTown town, IReadOnlyDictionary<string, IReadOnlyList<RoleView>> byTown, double miles) =>
        Towns.Where(t => t.Slug != town.Slug && byTown.ContainsKey(t.Slug))
            .Select(t => (Town: t, Roles: byTown[t.Slug].Count, Miles: GeoDistance.Miles(town.Centre, t.Centre)))
            .Where(x => x.Miles <= miles)
            .OrderBy(x => x.Miles)
            .ToList();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NotLetters();
}
