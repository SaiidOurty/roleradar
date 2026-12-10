namespace JobSignal.Core;

/// <summary>A group of listings judged to be the same underlying role.</summary>
public sealed class RoleCluster
{
    public required string Key { get; init; }
    public required IReadOnlyList<JobListing> Listings { get; init; }

    public JobListing Representative =>
        Listings.OrderByDescending(l => l.PosterType == PosterType.DirectEmployer)
                .ThenByDescending(l => l.HasDisclosedSalary)
                .ThenBy(l => l.FirstSeenAt)
                .First();

    public string Title => Representative.Title;
    public string Location => Representative.Location;
    public Seniority Seniority => SeniorityClassifier.FromTitle(Title);

    public IReadOnlyList<string> Posters =>
        Listings.Select(l => l.Company).Where(c => c.Length > 0)
                .DistinctBy(Text.PosterKey).OrderBy(c => c).ToList();

    public int AgencyPosterCount =>
        Listings.Where(l => l.PosterType == PosterType.Agency).Select(l => Text.PosterKey(l.Company)).Distinct().Count();

    public bool HasDirectEmployer => Listings.Any(l => l.PosterType == PosterType.DirectEmployer);
    public DateTimeOffset FirstSeenAt => Listings.Min(l => l.FirstSeenAt);
    public DateTimeOffset LastSeenAt => Listings.Max(l => l.LastSeenAt);

    public (decimal Min, decimal Max)? DisclosedSalary
    {
        get
        {
            var disclosed = Listings.Where(l => l.HasDisclosedSalary).ToList();
            if (disclosed.Count == 0) return null;
            var min = disclosed.Min(l => l.SalaryMin ?? l.SalaryMax!.Value);
            var max = disclosed.Max(l => l.SalaryMax ?? l.SalaryMin!.Value);
            return (min, max);
        }
    }

    /// <summary>
    /// Number of times the same advertiser re-published the same title under a new listing id.
    /// </summary>
    public int RepostCount =>
        Listings.GroupBy(l => (Text.PosterKey(l.Company), string.Join(' ', Text.TitleTokens(l.Title).Order())))
                .Sum(g => g.Select(l => l.SourceKey).Distinct().Count() - 1);
}

public sealed record ClusterOptions
{
    /// <summary>Minimum title-token similarity for two adverts to be candidates.</summary>
    public double TitleThreshold { get; init; } = 0.5;

    /// <summary>Description shingle similarity that confirms a match.</summary>
    public double DescriptionThreshold { get; init; } = 0.3;

    /// <summary>Title similarity strong enough to match on salary + location alone (agencies rewrite the text).</summary>
    public double StrongTitleThreshold { get; init; } = 0.75;
}

/// <summary>
/// Groups listings that describe the same role. Uses union-find over pairwise
/// matches so A~B and B~C puts A, B and C in one cluster.
/// </summary>
public static class DuplicateClusterer
{
    public static IReadOnlyList<RoleCluster> Cluster(IReadOnlyList<JobListing> listings, ClusterOptions? options = null)
    {
        options ??= new ClusterOptions();
        var n = listings.Count;
        var titles = listings.Select(l => Text.TitleTokens(l.Title)).ToArray();
        var shingles = listings.Select(l => Text.Shingles(l.Description)).ToArray();
        var posters = listings.Select(l => Text.PosterKey(l.Company)).ToArray();
        var seniority = listings.Select(l => SeniorityClassifier.FromTitle(l.Title)).ToArray();
        var parent = Enumerable.Range(0, n).ToArray();

        int Find(int x)
        {
            while (parent[x] != x) x = parent[x] = parent[parent[x]];
            return x;
        }

        for (var i = 0; i < n; i++)
        {
            for (var j = i + 1; j < n; j++)
            {
                if (IsSameRole(i, j)) parent[Find(i)] = Find(j);
            }
        }

        return Enumerable.Range(0, n)
            .GroupBy(Find)
            .Select(g =>
            {
                var members = g.Select(i => listings[i]).OrderBy(l => l.FirstSeenAt).ToList();
                return new RoleCluster { Key = StableKey(members), Listings = members };
            })
            .OrderByDescending(c => c.Listings.Count)
            .ThenByDescending(c => c.LastSeenAt)
            .ToList();

        bool IsSameRole(int i, int j)
        {
            var a = listings[i];
            var b = listings[j];
            if (a.Source == b.Source && a.ExternalId == b.ExternalId) return true;
            if (!SeniorityCompatible(seniority[i], seniority[j])) return false;

            // Two different companies hiring directly are two different jobs, however similar.
            if (a.PosterType == PosterType.DirectEmployer && b.PosterType == PosterType.DirectEmployer &&
                posters[i] != posters[j]) return false;

            var titleSim = Text.Jaccard(titles[i], titles[j]);
            if (titleSim < options.TitleThreshold) return false;

            // Same advertiser, same title, same place = a repost of the same advert.
            if (posters[i].Length > 0 && posters[i] == posters[j] && titleSim >= 0.99 && SameLocation(a, b))
                return true;

            if (Text.Jaccard(shingles[i], shingles[j]) >= options.DescriptionThreshold) return true;

            return titleSim >= options.StrongTitleThreshold && SameLocation(a, b) && SalariesOverlap(a, b);
        }
    }

    private static bool SeniorityCompatible(Seniority a, Seniority b) =>
        a == b || a == Seniority.Unknown || b == Seniority.Unknown;

    private static readonly HashSet<string> LocationNoise = ["city", "of", "greater", "uk", "united", "kingdom", "england", "and"];

    private static bool SameLocation(JobListing a, JobListing b)
    {
        static HashSet<string> Tokens(string location) =>
            Text.Canonicalise(location).Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(t => !LocationNoise.Contains(t)).ToHashSet();
        var la = Tokens(a.Location);
        var lb = Tokens(b.Location);
        if (la.Count == 0 || lb.Count == 0) return true;
        return la.Overlaps(lb);
    }

    private static bool SalariesOverlap(JobListing a, JobListing b)
    {
        if (!a.HasDisclosedSalary || !b.HasDisclosedSalary) return true;
        var aMin = a.SalaryMin ?? a.SalaryMax!.Value;
        var aMax = a.SalaryMax ?? a.SalaryMin!.Value;
        var bMin = b.SalaryMin ?? b.SalaryMax!.Value;
        var bMax = b.SalaryMax ?? b.SalaryMin!.Value;
        return aMin <= bMax * 1.1m && bMin <= aMax * 1.1m;
    }

    private static string StableKey(IEnumerable<JobListing> members)
    {
        var first = members.OrderBy(l => l.FirstSeenAt).ThenBy(l => l.SourceKey, StringComparer.Ordinal).First();
        return $"{first.Source.ToString().ToLowerInvariant()}-{first.ExternalId}";
    }
}
