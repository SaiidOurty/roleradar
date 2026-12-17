namespace RoleRadar.Core;

/// <summary>A group of listings judged to be the same underlying role.</summary>
public sealed class RoleCluster
{
    public required string Key { get; init; }
    public required IReadOnlyList<JobListing> Listings { get; init; }

    /// <summary>Key of the <see cref="JobCategory"/> this role belongs to. Roles never span categories.</summary>
    public string Category { get; init; } = Categories.DefaultKey;

    // Listings never change after construction, so each derived value is computed once on first use:
    // the UI reads Representative, Posters and friends many times per render.
    private JobListing? _representative;
    private IReadOnlyList<string>? _posters, _locations;
    private WorkArrangement? _arrangement;
    private int? _agencyPosterCount, _repostCount;
    private (decimal Min, decimal Max)? _salary;
    private bool _salaryComputed;

    public JobListing Representative => _representative ??=
        Listings.OrderByDescending(l => l.PosterType == PosterType.DirectEmployer)
                .ThenByDescending(l => l.HasDisclosedSalary)
                .ThenBy(l => l.FirstSeenAt)
                .First();

    /// <summary>
    /// The key a role made from this advert gets when it is the role's first ("reed-57512841"). A role keeps its key
    /// while its first advert stays in it; links and applications made under an older key find the role holding that
    /// advert (<see cref="Holds"/>).
    /// </summary>
    public static string KeyOf(JobListing listing) => $"{listing.Source.ToString().ToLowerInvariant()}-{listing.ExternalId}";

    /// <summary>Whether the advert a role key names is one of this role's.</summary>
    public bool Holds(string key) => Listings.Any(l => KeyOf(l) == key);

    public string Title => Representative.Title;
    public string Location => Representative.Location;
    public Seniority Seniority => SeniorityClassifier.FromTitle(Title);

    /// <summary>Title tokens, kept for search so typing doesn't re-tokenise every title.</summary>
    public IReadOnlySet<string> TitleTokens => _titleTokens ??= Text.TitleTokens(Title);
    private IReadOnlySet<string>? _titleTokens;

    public IReadOnlyList<string> Posters => _posters ??=
        Listings.Select(l => l.Company).Where(c => c.Length > 0)
                .DistinctBy(Text.PosterKey).OrderBy(c => c).ToList();

    public int AgencyPosterCount => _agencyPosterCount ??=
        Listings.Where(l => l.PosterType == PosterType.Agency).Select(l => Text.PosterKey(l.Company)).Distinct().Count();

    /// <summary>
    /// Adverts for this role counting each advertiser's copy on another job board once:
    /// per advertiser, the most adverts it has on any single board.
    /// </summary>
    public int DistinctAdverts =>
        Listings.GroupBy(l => Text.PosterKey(l.Company) is { Length: > 0 } key ? key : l.SourceKey)
                .Sum(g => g.CountBy(l => l.Source).Max(kv => kv.Value));

    public bool HasDirectEmployer =>Listings.Any(l => l.PosterType == PosterType.DirectEmployer);

    /// <summary>Distinct places this role is advertised under, representative's first.</summary>
    // One name per town or city, so "London" and "London, UK" are one place, not a job spread across two.
    public IReadOnlyList<string> Locations => _locations ??=
        Listings.Select(l => l.Location).Prepend(Representative.Location)
                .Select(UkPlace.Name).OfType<string>()
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    /// <summary>When the role was first advertised, by any advertiser (see <see cref="JobListing.AdvertisedFrom"/>).</summary>
    public DateTimeOffset FirstAdvertisedAt => Listings.Min(l => l.AdvertisedFrom);
    public DateTimeOffset LastSeenAt => Listings.Max(l => l.LastSeenAt);

    /// <summary>When Role Radar first saw any of this role's adverts (not the board's posting date): what "new to you" uses.</summary>
    public DateTimeOffset FirstSeenAt => Listings.Min(l => l.FirstSeenAt);

    /// <summary>
    /// Applications through the job board across this role's adverts, and when the oldest of those counts was taken;
    /// null when no advert has a count. A sum, so someone who applied to two adverts is counted twice.
    /// </summary>
    public (int Total, DateTimeOffset AsOf)? Applications =>
        Listings.DistinctBy(l => l.SourceKey).Where(l => l.ApplicationCount is not null && l.DetailsReadAt is not null).ToList() is { Count: > 0 } counted
            ? (counted.Sum(l => l.ApplicationCount!.Value), counted.Min(l => l.DetailsReadAt!.Value))
            : null;

    /// <summary>Remote, hybrid or office working, and contract terms, as most of its adverts state them.</summary>
    public WorkArrangement Arrangement => _arrangement ??= WorkArrangements.ForRole(this);

    public (decimal Min, decimal Max)? DisclosedSalary
    {
        get
        {
            if (_salaryComputed) return _salary;
            var ranges = Listings.Select(l => l.SalaryRange).OfType<(decimal Min, decimal Max)>().ToList();
            _salary = ranges.Count == 0 ? null : (ranges.Min(r => r.Min), ranges.Max(r => r.Max));
            _salaryComputed = true;
            return _salary;
        }
    }

    /// <summary>
    /// What <see cref="DisclosedSalary"/> is per, when every advert stating pay gives the same period; null when any
    /// of them doesn't say, or they disagree.
    /// </summary>
    public PayPeriod? SalaryPeriod =>
        Listings.Where(l => l.SalaryRange is not null).Select(l => Pay.PeriodOf(l.SalaryType)).Distinct().ToList() is [{ } only] ? only : null;

    /// <summary>Gap after which the same advertiser publishing the role again counts as a repost.</summary>
    public static readonly TimeSpan RepostGap = TimeSpan.FromDays(7);

    /// <summary>
    /// Number of times the same advertiser re-published this role as a new listing at least
    /// <see cref="RepostGap"/> after its previous posting. Same-day copies (e.g. one advert in
    /// two cities) are duplicates, not reposts. Dates are only compared within one job board:
    /// an aggregator picks adverts up days after the original board, which is not a repost.
    /// </summary>
    public int RepostCount => _repostCount ??= CountReposts(Listings);

    /// <summary>
    /// Reposts among some adverts, by the rule <see cref="RepostCount"/> describes. The one place that rule lives:
    /// advertiser report cards count one advertiser's reposts with it too.
    /// </summary>
    public static int CountReposts(IEnumerable<JobListing> listings) =>
        listings.GroupBy(l => (Text.PosterKey(l.Company), l.Source))
                .Sum(g =>
                {
                    var posted = g.DistinctBy(l => l.SourceKey).Select(l => l.AdvertisedFrom).Order().ToList();
                    return posted.Zip(posted.Skip(1)).Count(p => p.Second - p.First >= RepostGap);
                });

}

public sealed record ClusterOptions
{
    /// <summary>Minimum title-token similarity for two adverts to be candidates.</summary>
    public double TitleThreshold { get; init; } = 0.5;

    /// <summary>Description shingle similarity that confirms a match.</summary>
    public double DescriptionThreshold { get; init; } = 0.3;

    /// <summary>Title similarity strong enough to match on salary + location alone (agencies rewrite the text).</summary>
    public double StrongTitleThreshold { get; init; } = 0.75;

    /// <summary>Title-only matches need at least this many title tokens; ".NET Developer" is too generic.</summary>
    public int SpecificTitleTokens { get; init; } = 3;

    /// <summary>Raw text similarity for two adverts by the same advertiser to be the same advert.</summary>
    public double SameAdvertiserCopyThreshold { get; init; } = 0.85;

    /// <summary>
    /// A shingle an advertiser uses in at least this many of its adverts is treated as its template
    /// boilerplate and ignored when comparing against other advertisers.
    /// </summary>
    public int BoilerplateMinAdverts { get; init; } = 3;

    /// <summary>
    /// One advertiser's adverts in one role must state pay in one band: the same period (a year, a day or an hour), and
    /// the highest midpoint at most this much times the lowest. Wider than that, they are different openings that share
    /// a template (#77). A London premium of up to 25% stays one role.
    /// </summary>
    public decimal PayBandWidth { get; init; } = 1.25m;
}

/// <summary>
/// Groups listings that describe the same role. Uses union-find over pairwise
/// matches so A~B and B~C puts A, B and C in one cluster, except that two groups never join when that would put one
/// advertiser's adverts from different pay bands in one role (<see cref="ClusterOptions.PayBandWidth"/>).
/// Pairs are compared oldest advert first, so the result doesn't depend on the order adverts arrive in.
/// </summary>
public static class DuplicateClusterer
{
    public static IReadOnlyList<RoleCluster> Cluster(IReadOnlyList<JobListing> listings, ClusterOptions? options = null, string category = Categories.DefaultKey)
    {
        options ??= new ClusterOptions();
        var n = listings.Count;
        // Every pair is compared, so tokens become sorted integer ids once up front:
        // similarity is then a merge of two int arrays, with no string hashing per pair.
        var vocabulary = new Dictionary<string, int>(StringComparer.Ordinal);
        var rawShingles = listings.Select(l => Text.Shingles(l.Description)).ToArray();
        var posters = listings.Select(l => Text.PosterKey(l.Company)).ToArray();
        var titles = listings.Select(l => ToIds(Text.TitleTokens(l.Title), vocabulary)).ToArray();
        var shingles = rawShingles.Select(set => ToIds(set, vocabulary)).ToArray();
        var distinctive = WithoutAdvertiserBoilerplate(rawShingles, posters, options.BoilerplateMinAdverts)
            .Select(set => ToIds(set, vocabulary)).ToArray();
        var seniority = listings.Select(l => SeniorityClassifier.FromTitle(l.Title)).ToArray();
        var parent = Enumerable.Range(0, n).ToArray();
        var bands = PayBands(listings, posters, options.PayBandWidth);
        // Per group (at its root): the pay band each advertiser in it is in.
        var groupBands = bands.Select((band, i) => band is { } b ? new Dictionary<string, int> { [posters[i]] = b } : null).ToArray();
        var order = Enumerable.Range(0, n)
            .OrderBy(i => listings[i].FirstSeenAt).ThenBy(i => listings[i].SourceKey, StringComparer.Ordinal).ToArray();

        int Find(int x)
        {
            while (parent[x] != x) x = parent[x] = parent[parent[x]];
            return x;
        }

        for (var p = 0; p < n; p++)
        {
            for (var q = p + 1; q < n; q++)
            {
                int i = order[p], j = order[q];
                if (Find(i) != Find(j) && IsSameRole(i, j)) Join(Find(i), Find(j));
            }
        }

        return Enumerable.Range(0, n)
            .GroupBy(Find)
            .Select(g =>
            {
                var members = g.Select(i => listings[i]).OrderBy(l => l.FirstSeenAt).ToList();
                return new RoleCluster { Key = StableKey(members), Listings = members, Category = category };
            })
            .OrderByDescending(c => c.Listings.Count)
            .ThenByDescending(c => c.LastSeenAt)
            .ToList();

        void Join(int a, int b)
        {
            var (from, to) = (groupBands[a], groupBands[b]);
            if (from is not null && to is not null)
            {
                if (from.Any(kv => to.TryGetValue(kv.Key, out var band) && band != kv.Value)) return;
                foreach (var (poster, band) in from) to[poster] = band;
            }
            parent[a] = b;
            groupBands[b] = to ?? from;
        }

        bool IsSameRole(int i, int j)
        {
            var a = listings[i];
            var b = listings[j];
            if (a.Source == b.Source && a.ExternalId == b.ExternalId) return true;
            if (!SeniorityCompatible(seniority[i], seniority[j])) return false;

            // Two different companies hiring directly are two different jobs, however similar,
            // unless one advert is a word-for-word copy of the other (group companies cross-posting).
            if (a.PosterType == PosterType.DirectEmployer && b.PosterType == PosterType.DirectEmployer &&
                posters[i] != posters[j])
                return AtLeast(shingles[i], shingles[j], options.SameAdvertiserCopyThreshold);

            var titleSim = Jaccard(titles[i], titles[j]);
            if (titleSim < options.TitleThreshold) return false;

            // One advertiser: agencies run many different openings under one generic title and
            // template, so only a near-identical copy of the advert is the same role.
            if (posters[i].Length > 0 && posters[i] == posters[j])
            {
                if (a.Source == b.Source)
                    return AtLeast(shingles[i], shingles[j], options.SameAdvertiserCopyThreshold);
                // Different job boards clean snippets differently: fall back to title, place and pay.
                // An advert with no usable place ("UK") is not "the same place": it would link every town's copy (#77).
                return titleSim >= 0.99 && SameLocation(a, b, unknownMatches: false) && SalariesOverlap(a, b);
            }

            if (AtLeast(distinctive[i], distinctive[j], options.DescriptionThreshold)) return true;

            // Weakest evidence: a near-identical, specific title. Unknown is not a match here:
            // an advert stating no town or no salary would otherwise join every similar title in
            // the country, and union-find would chain unrelated roles together through it.
            return titleSim >= options.StrongTitleThreshold &&
                   Math.Min(titles[i].Length, titles[j].Length) >= options.SpecificTitleTokens &&
                   SameLocation(a, b, unknownMatches: false) && SalariesOverlap(a, b, unknownMatches: false);
        }
    }

    /// <summary>
    /// Each advert's pay band within its advertiser (null without an advertiser or stated pay). Per advertiser and
    /// period, from the lowest midpoint up: a new band starts above <paramref name="width"/> times the band's lowest.
    /// The period is the board's stated one, or else by size (above <see cref="Pay.DayRateCeiling"/> a year).
    /// </summary>
    private static int?[] PayBands(IReadOnlyList<JobListing> listings, string[] posters, decimal width)
    {
        var bands = new int?[listings.Count];
        var next = 0;
        var paid = Enumerable.Range(0, listings.Count)
            .Where(i => posters[i].Length > 0 && listings[i].SalaryRange is not null)
            .Select(i => (Index: i, Mid: Pay.Midpoint(listings[i].SalaryRange!.Value)))
            .Select(x => (x.Index, x.Mid, Period: Pay.PeriodOf(listings[x.Index].SalaryType) ?? (x.Mid > Pay.DayRateCeiling ? PayPeriod.Year : PayPeriod.Day)));
        foreach (var advertiser in paid.GroupBy(x => (Poster: posters[x.Index], x.Period)))
        {
            decimal? lowest = null;
            foreach (var x in advertiser.OrderBy(x => x.Mid))
            {
                if (lowest is null || x.Mid > lowest * width) { lowest = x.Mid; next++; }
                bands[x.Index] = next;
            }
        }
        return bands;
    }

    /// <summary>
    /// Removes each advertiser's template text: shingles it repeats across many of its own adverts.
    /// What is left is what makes each advert specific (client, product, location).
    /// </summary>
    private static IReadOnlySet<string>[] WithoutAdvertiserBoilerplate(IReadOnlySet<string>[] shingles, string[] posters, int minAdverts)
    {
        var boilerplate = Enumerable.Range(0, shingles.Length)
            .Where(i => posters[i].Length > 0)
            .GroupBy(i => posters[i])
            .Where(g => g.Count() >= minAdverts)
            .ToDictionary(
                g => g.Key,
                g => g.SelectMany(i => shingles[i]).CountBy(s => s)
                      .Where(kv => kv.Value >= minAdverts).Select(kv => kv.Key).ToHashSet());

        return shingles.Select((set, i) =>
                boilerplate.TryGetValue(posters[i], out var common) ? set.Where(s => !common.Contains(s)).ToHashSet() : set)
            .ToArray();
    }

    private static int[] ToIds(IReadOnlySet<string> set, Dictionary<string, int> vocabulary)
    {
        var ids = new int[set.Count];
        var k = 0;
        foreach (var token in set)
        {
            if (!vocabulary.TryGetValue(token, out var id)) vocabulary[token] = id = vocabulary.Count;
            ids[k++] = id;
        }
        Array.Sort(ids);
        return ids;
    }

    /// <summary>Jaccard similarity of two sorted id sets; same result as <see cref="Text.Jaccard"/>.</summary>
    internal static double Jaccard(int[] a, int[] b)
    {
        if (a.Length == 0 && b.Length == 0) return 0;
        int i = 0, j = 0, shared = 0;
        while (i < a.Length && j < b.Length)
        {
            if (a[i] == b[j]) { shared++; i++; j++; }
            else if (a[i] < b[j]) i++;
            else j++;
        }
        return (double)shared / (a.Length + b.Length - shared);
    }

    /// <summary>
    /// Jaccard(a, b) >= threshold. Jaccard can't exceed smaller/larger set size,
    /// so most unrelated pairs are rejected without comparing any tokens.
    /// </summary>
    private static bool AtLeast(int[] a, int[] b, double threshold)
    {
        var (small, large) = a.Length <= b.Length ? (a.Length, b.Length) : (b.Length, a.Length);
        if (large == 0 || small < threshold * large) return false;
        return Jaccard(a, b) >= threshold;
    }

    private static bool SeniorityCompatible(Seniority a, Seniority b) =>
        a == b || a == Seniority.Unknown || b == Seniority.Unknown;

    private static readonly HashSet<string> LocationNoise = ["city", "of", "greater", "uk", "united", "kingdom", "england", "and"];

    private static bool SameLocation(JobListing a, JobListing b, bool unknownMatches = true)
    {
        static HashSet<string> Tokens(string location) =>
            Text.Canonicalise(location).Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(t => !LocationNoise.Contains(t)).ToHashSet();
        var la = Tokens(a.Location);
        var lb = Tokens(b.Location);
        if (la.Count == 0 || lb.Count == 0) return unknownMatches;
        return la.Overlaps(lb);
    }

    private static bool SalariesOverlap(JobListing a, JobListing b, bool unknownMatches = true)
    {
        if (a.SalaryRange is not { } ra || b.SalaryRange is not { } rb) return unknownMatches;
        return ra.Min <= rb.Max * 1.1m && rb.Min <= ra.Max * 1.1m;
    }

    private static string StableKey(IEnumerable<JobListing> members)
    {
        return RoleCluster.KeyOf(members.OrderBy(l => l.FirstSeenAt).ThenBy(l => l.SourceKey, StringComparer.Ordinal).First());
    }
}
