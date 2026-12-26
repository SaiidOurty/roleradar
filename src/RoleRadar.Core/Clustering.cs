namespace RoleRadar.Core;

/// <summary>A group of listings judged to be the same underlying role.</summary>
public sealed class RoleCluster
{
    public required string Key { get; init; }
    public required IReadOnlyList<JobListing> Listings { get; init; }

    /// <summary>Key of the <see cref="JobCategory"/> this role belongs to. Roles never span categories.</summary>
    public string Category { get; init; } = Categories.DotNetKey;   // internal default only: the analysis always sets it

    // Listings never change after construction, so each derived value is computed once on first use:
    // the UI reads Representative, Posters and friends many times per render.
    private JobListing? _representative;
    private IReadOnlyList<string>? _posters, _locations;
    private WorkArrangement? _arrangement;
    private int? _agencyPosterCount, _repostCount;
    private RolePay? _pay;
    private bool _payComputed;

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

    /// <summary>
    /// The link to the role's advert on its job board: the representative advert's, or, when that has none, the first
    /// advert that has one (#169). Null when no advert has a link.
    /// </summary>
    public string? AdvertUrl =>
        new[] { Representative }.Concat(Listings).Select(l => l.Url).FirstOrDefault(u => !string.IsNullOrWhiteSpace(u));

    public string Title => Representative.Title;
    public string Location => Representative.Location;
    /// <summary>
    /// The title's level; when the title doesn't say, the level most of its adverts describe in their full text (#163).
    /// Grouping adverts into roles still compares titles only.
    /// </summary>
    public Seniority Seniority => _seniority ??= SeniorityClassifier.FromTitle(Title) is var titled and not Seniority.Unknown
        ? titled
        : Listings.Select(l => ArrangementText.Level(AdvertText.Codes(l.TextSignals))).Where(s => s != Seniority.Unknown)
            .GroupBy(s => s).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Key).Select(g => g.Key).FirstOrDefault();
    private Seniority? _seniority;

    /// <summary>What its adverts say people must have or accept (clearance, nationality, a licence, shifts): <see cref="HardRequirements"/>.</summary>
    public IReadOnlyList<HardRequirement> Requirements => _requirements ??= HardRequirements.For(this);
    private IReadOnlyList<HardRequirement>? _requirements;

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

    /// <summary>The role's stated pay in its main period (<see cref="RolePay"/>); null when no advert states pay.</summary>
    public RolePay? Pay
    {
        get
        {
            if (_payComputed) return _pay;
            _pay = RoleRadar.Core.Pay.OfRole(Listings);
            _payComputed = true;
            return _pay;
        }
    }

    /// <summary>The stated pay range in the role's main period; adverts paid per another period are left out.</summary>
    public (decimal Min, decimal Max)? DisclosedSalary => Pay is { } pay ? (pay.Min, pay.Max) : null;

    /// <summary>
    /// What <see cref="DisclosedSalary"/> is per, when every advert in the role's main period states it; null when the
    /// period is inferred, so the page never shows a guessed "/day".
    /// </summary>
    public PayPeriod? SalaryPeriod => Pay is { PeriodStated: true } pay ? pay.Period : null;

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
    /// the highest midpoint at most this much times the lowest, among that role's adverts only. Wider than that, they are
    /// different openings that share a template (#77). A London premium of up to 25% stays one role.
    /// </summary>
    public decimal PayBandWidth { get; init; } = 1.25m;

    /// <summary>
    /// How alike two adverts' full-text fingerprints must be to be copies of one advert (#215), whatever their title,
    /// town or advertiser: <see cref="AdvertFingerprint"/> leaves out the parts copies change.
    /// </summary>
    public double FingerprintThreshold { get; init; } = PlaceSpread.CopyThreshold;

    /// <summary>
    /// Copies found by fingerprint must go up within this long of each other: an advertiser re-using its text for a
    /// later opening months on is a new role, not a copy.
    /// </summary>
    public TimeSpan CopyWindow { get; init; } = TimeSpan.FromDays(14);
}

/// <summary>
/// Groups listings that describe the same role. Uses union-find over pairwise
/// matches so A~B and B~C puts A, B and C in one cluster, except that two groups never join when that would put one
/// advertiser's adverts outside one pay band in one role (<see cref="ClusterOptions.PayBandWidth"/>). That is decided
/// per role, from the adverts in it, so another job the advertiser posts never moves a role's edges.
/// Pairs are compared oldest advert first, so the result doesn't depend on the order adverts arrive in.
/// </summary>
public static class DuplicateClusterer
{
    public static IReadOnlyList<RoleCluster> Cluster(IReadOnlyList<JobListing> listings, ClusterOptions? options = null, string category = Categories.DotNetKey)
    {
        options ??= new ClusterOptions();
        var n = listings.Count;
        // Every pair is compared, so tokens become sorted integer ids once up front:
        // similarity is then a merge of two int arrays, with no string hashing per pair.
        var vocabulary = new Dictionary<string, int>(StringComparer.Ordinal);
        var rawShingles = listings.Select(l => Text.Shingles(l.Description)).ToArray();
        var posters = listings.Select(l => Text.PosterKey(l.Company)).ToArray();
        var titles = listings.Select(l => ToIds(Text.TitleTokens(UkPlace.TitleWithoutPlace(l.Title, l.Location)), vocabulary)).ToArray();
        var shingles = rawShingles.Select(set => ToIds(set, vocabulary)).ToArray();
        var distinctive = WithoutAdvertiserBoilerplate(rawShingles, posters, options.BoilerplateMinAdverts)
            .Select(set => ToIds(set, vocabulary)).ToArray();
        var seniority = listings.Select(l => SeniorityClassifier.FromTitle(l.Title)).ToArray();
        var fingerprints = listings.Select(l => AdvertFingerprint.Parse(l.Fingerprint)).ToArray();
        var parent = Enumerable.Range(0, n).ToArray();
        // Per group (at its root): the period and lowest and highest pay midpoint of each advertiser's adverts in it.
        var groupPay = Enumerable.Range(0, n)
            .Select(i => PayOf(listings[i], posters[i]) is { } pay ? new Dictionary<string, PayRange> { [posters[i]] = pay } : null)
            .ToArray();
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

        // Joins two groups unless, for an advertiser in both, its adverts together would state different periods or
        // have the highest midpoint more than PayBandWidth times the lowest.
        void Join(int a, int b)
        {
            var (from, to) = (groupPay[a], groupPay[b]);
            if (from is not null && to is not null)
            {
                foreach (var (poster, pay) in from)
                {
                    if (!to.TryGetValue(poster, out var other)) continue;
                    if (pay.With(other) is not { } joined || joined.Highest > options.PayBandWidth * joined.Lowest) return;
                }
                foreach (var (poster, pay) in from) to[poster] = to.TryGetValue(poster, out var other) ? pay.With(other)!.Value : pay;
            }
            parent[a] = b;
            groupPay[b] = to ?? from;
        }

        bool IsSameRole(int i, int j)
        {
            var a = listings[i];
            var b = listings[j];
            if (a.Source == b.Source && a.ExternalId == b.ExternalId) return true;

            // Strongest evidence: the full text of both adverts, once the town, pay, dates and sign-off are taken out,
            // is the same (#215). A copy in another city, under a reworded title or by an agency copying another.
            if (fingerprints[i] is { } fi && fingerprints[j] is { } fj &&
                (a.AdvertisedFrom - b.AdvertisedFrom).Duration() <= options.CopyWindow &&
                AdvertFingerprint.Similarity(fi, fj) >= options.FingerprintThreshold)
                return true;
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

    /// <summary>One advertiser's stated pay in a group: its period and lowest and highest midpoint.</summary>
    private readonly record struct PayRange(PayPeriod Period, decimal Lowest, decimal Highest)
    {
        /// <summary>Both ranges as one; null when their periods differ.</summary>
        public PayRange? With(PayRange other) => other.Period == Period
            ? new PayRange(Period, Math.Min(Lowest, other.Lowest), Math.Max(Highest, other.Highest))
            : null;
    }

    /// <summary>
    /// An advert's pay as a range of one midpoint, for the pay band check; null without an advertiser or stated pay.
    /// The period is the board's stated one, or else inferred (<see cref="Pay.Of"/>).
    /// </summary>
    private static PayRange? PayOf(JobListing listing, string poster) =>
        poster.Length > 0 && Pay.Of(listing) is { } pay ? new PayRange(pay.Period, pay.Midpoint, pay.Midpoint) : null;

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
                .Where(t => !LocationNoise.Contains(t)).Select(UkPlace.CountyAsTown).ToHashSet();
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
