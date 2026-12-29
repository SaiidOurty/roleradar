namespace RoleRadar.Core;

/// <param name="Stack">The skills its adverts mention most, from its category's list: what makes a vague title specific.</param>
/// <param name="Visa">The visa picture, when the sponsor register has been read (see <see cref="VisaChecks.For"/>).</param>
/// <param name="Spread">Set when one advertiser lists the role in many places (<see cref="PlaceSpread"/>).</param>
/// <param name="AboveMarket">Set when its advertised salary is above market (<see cref="Core.AboveMarket.Mark"/>).</param>
public sealed record RoleView(RoleCluster Cluster, RoleSignal Signal, SalaryEstimate? EstimatedSalary, IReadOnlyList<string>? Stack = null,
    VisaOutlook? Visa = null, PlaceSpread? Spread = null, AboveMarket? AboveMarket = null)
{
    /// <summary>The employer advertises it itself, can sponsor a Skilled Worker visa, and no advert says it won't.</summary>
    public bool VisaSponsor => Visa is { Sponsors: true };

    /// <summary>Likely a paid course rather than a job (#167): see <see cref="Core.TrainingScheme"/>.</summary>
    public bool TrainingScheme => Signal.Flags.Any(f => f.Code == Core.TrainingScheme.FlagCode);
}

public sealed record MarketStats(
    int TotalListings,
    int UniqueRoles,
    double DuplicateShare,
    double AgencyShare,
    double HiddenSalaryShare,
    int RepostedRoles,
    int MultiAgencyRoles);

/// <param name="Stats">Across every category.</param>
/// <param name="CategoryStats">Per category key; a category with no adverts is absent.</param>
public sealed record MarketSnapshot(
    DateTimeOffset GeneratedAt,
    MarketStats Stats,
    IReadOnlyList<RoleView> Roles,
    IReadOnlyDictionary<string, MarketStats> CategoryStats,
    IReadOnlyDictionary<string, CompanyRecord>? Companies = null,
    IReadOnlyDictionary<string, VisaSponsor>? Sponsors = null)
{
    /// <summary>
    /// Roles seen on a job board since this time are live: still advertised. Set by whoever builds the snapshot
    /// from its live window; the default counts every role as live.
    /// </summary>
    public DateTimeOffset LiveSince { get; init; } = DateTimeOffset.MinValue;

    /// <summary>
    /// Seen in the live window and with at least one advert there that isn't closed (#165): Reed's search keeps returning
    /// some adverts it has closed.
    /// </summary>
    public bool IsLive(RoleCluster cluster) =>
        cluster.LastSeenAt >= LiveSince && cluster.Listings.Any(l => l.LastSeenAt >= LiveSince && !AdvertClosure.IsClosed(l, GeneratedAt));

    /// <summary>Seen in the live window but every advert there is closed (#165): Reed says the job has expired.</summary>
    public bool IsClosed(RoleCluster cluster) => cluster.LastSeenAt >= LiveSince && !IsLive(cluster);

    /// <summary>"Still advertised", "Advert closed" or "Last seen 5 days ago": the role page and the applied list agree.</summary>
    public string AdvertisedText(RoleCluster cluster, Func<DateTimeOffset, string> ago) =>
        IsLive(cluster) ? "Still advertised" : IsClosed(cluster) ? "Advert closed" : $"Last seen {ago(cluster.LastSeenAt)}";

    /// <summary>The snapshot with each role's <see cref="RoleView.AboveMarket"/> set against the live roles; call once <see cref="LiveSince"/> is set.</summary>
    public MarketSnapshot WithAboveMarket() => this with { Roles = AboveMarket.Mark(Roles, r => IsLive(r.Cluster)) };

    /// <summary>
    /// Coordinates of the place names that have them, by <see cref="PlaceLocator.Key"/>. Set by whoever builds the
    /// snapshot from the stored locations; empty when none are known.
    /// </summary>
    public IReadOnlyDictionary<string, GeoPoint> Places { get; init; } = new Dictionary<string, GeoPoint>();

    /// <summary>Where a place name (as <see cref="RoleCluster.Locations"/> lists it) is, if known.</summary>
    public GeoPoint? PointOf(string place) => Locate(Places, place);

    internal static GeoPoint? Locate(IReadOnlyDictionary<string, GeoPoint>? places, string place) =>
        places is not null && places.TryGetValue(PlaceLocator.Key(place), out var point) ? point : null;

    /// <summary>Whether at least one of the role's places has coordinates.</summary>
    public bool IsLocated(RoleCluster cluster) => cluster.Locations.Any(place => PointOf(place) is not null);

    /// <summary>True when the roles are the synthetic demo dataset, not real adverts.</summary>
    public bool IsDemo => Roles.Any(r => r.Cluster.Listings.Any(l => l.Source == JobSource.Demo));

    public MarketStats StatsFor(string? category) =>
        category is null ? Stats : CategoryStats.GetValueOrDefault(category) ?? Empty;

    public IEnumerable<RoleView> RolesIn(string? category) =>
        category is null ? Roles : Roles.Where(r => r.Cluster.Category == category);

    public IEnumerable<RoleView> LiveRoles => Roles.Where(r => IsLive(r.Cluster));

    public IEnumerable<RoleView> LiveRolesIn(string? category) => RolesIn(category).Where(r => IsLive(r.Cluster));

    /// <summary>
    /// The role with this key or, when the key is older than the role's current one, the role holding the advert it
    /// names (<see cref="RoleCluster.Holds"/>); when that advert has been left out of the analysis, the role holding its
    /// former clustermates (<see cref="FormerRoles"/>); otherwise null.
    /// </summary>
    public RoleView? Find(string key) =>
        Held(key) ?? (FormerRoles.TryGetValue(key, out var former) ? Roles.FirstOrDefault(r => r.Cluster.Key == former) : null);

    private RoleView? Held(string key) => Roles.FirstOrDefault(r => r.Cluster.Key == key) ?? Roles.FirstOrDefault(r => r.Cluster.Holds(key));

    /// <summary>The key names an advert left out of the analysis, and <see cref="Find"/> answered with its former clustermates' role.</summary>
    public bool FoundThroughExcludedAdvert(string key) => Held(key) is null && Find(key) is not null;

    /// <summary>Left-out advert keys and the roles they now point to (<see cref="Core.FormerRoles.Map"/>). Empty by default.</summary>
    public IReadOnlyDictionary<string, string> FormerRoles { get; init; } = new Dictionary<string, string>();

    private IReadOnlyList<IReadOnlySet<string>[]>? _advertShingles;

    /// <summary>
    /// The text fingerprint of every advert, per role (in <see cref="Roles"/> order), worked out once per snapshot
    /// rather than on every advert check.
    /// </summary>
    public IReadOnlyList<IReadOnlySet<string>[]> AdvertShingles =>
        LazyInitializer.EnsureInitialized(ref _advertShingles,
            () => Roles.Select(r => r.Cluster.Listings.Select(l => Text.Shingles(l.Description)).ToArray()).ToList());

    /// <summary>
    /// The live roles closest to a pasted advert, closest first, each with why (<see cref="AdvertLikeness"/>): the same
    /// advertiser and title, similar text, or a similar title in the same area or elsewhere. Empty only when nothing
    /// passes the low thresholds. Used by "Check an advert" (round 3, PR 10: three closest, not "no similar role").
    /// </summary>
    public IReadOnlyList<AdvertLikeness> SimilarTo(string title, string text, int take = 3)
    {
        var titleTokens = Text.TitleTokens(title);
        var shingles = Text.Shingles(text);
        if (titleTokens.Count == 0 && shingles.Count == 0) return [];
        var pasted = $" {Text.Canonicalise($"{title} {text}")} ";
        var fingerprints = AdvertShingles;
        return Roles
            .Select((r, i) => (Role: r, Index: i))
            .Where(x => IsLive(x.Role.Cluster))
            .Select(x => AdvertLikeness.Of(x.Role, titleTokens, shingles, fingerprints[x.Index], pasted))
            .OfType<AdvertLikeness>()
            .OrderBy(x => x.Kind == LikenessKind.SameAdvertiserAndTitle ? 0 : 1)
            .ThenByDescending(x => x.Similarity)
            .Take(take)
            .ToList();
    }

    /// <summary>The Companies House record for an advertiser name, if one has been checked.</summary>
    public CompanyRecord? CompanyFor(string advertiser) =>
        Companies?.GetValueOrDefault(Text.PosterKey(advertiser));

    /// <summary>
    /// Every named advertiser's kind by <see cref="Text.PosterKey"/>, worked out once over every role before they were scored
    /// (round 4, PR 12). Empty for a snapshot built without it.
    /// </summary>
    public IReadOnlyDictionary<string, AdvertiserKind> AdvertiserKinds { get; init; } = new Dictionary<string, AdvertiserKind>();

    /// <summary>
    /// The kind of advertiser behind an advert, as the Advertisers page labels it: eFinancialCareers is a job board and a
    /// training provider isn't a direct employer, whatever the job board's own flag says (round 4, PR 12).
    /// </summary>
    public AdvertiserKind KindOf(JobListing advert) =>
        AdvertiserKinds.TryGetValue(Text.PosterKey(advert.Company), out var kind) ? kind : AdvertiserTypes.Plain(advert);

    private IReadOnlyDictionary<string, AdvertiserReport>? _advertisers;

    /// <summary>
    /// An advertiser's report card over every role held (its kind and the high-volume flag, round 3, PR 06), worked out
    /// once per snapshot; null for a name with no adverts.
    /// </summary>
    public AdvertiserReport? AdvertiserFor(string advertiser) =>
        (_advertisers ??= Insights.Advertisers(Roles, 1, CompanyFor, GeneratedAt, KindOf).ToDictionary(a => a.Key, StringComparer.Ordinal))
        .GetValueOrDefault(Text.PosterKey(advertiser));

    /// <summary>The advertiser's entry on the register of licensed visa sponsors, if it has one.</summary>
    public VisaSponsor? SponsorFor(string advertiser) =>
        Sponsors?.GetValueOrDefault(VisaSponsors.Key(advertiser));

    /// <summary>The register entry of the employer behind an advert; null for agencies, job boards and recruiters.</summary>
    public VisaSponsor? EmployerSponsor(JobListing listing) =>
        Sponsors is null ? null : VisaSponsors.EmployerSponsor(listing, Sponsors, CompanyFor);

    private static readonly MarketStats Empty = new(0, 0, 0, 0, 0, 0, 0);
}

/// <summary>Runs classification, clustering, scoring and salary estimation over a set of listings.</summary>
public static class MarketAnalyzer
{
    /// <param name="companies">Companies House records keyed by <see cref="Text.PosterKey"/>, when checks are on.</param>
    /// <param name="places">Coordinates of place names by <see cref="PlaceLocator.Key"/>, when known: they become the
    /// snapshot's <see cref="MarketSnapshot.Places"/> and find roles listed in many places.</param>
    public static MarketSnapshot Analyze(IReadOnlyList<JobListing> listings, DateTimeOffset now, ClusterOptions? options = null,
        IReadOnlyDictionary<string, CompanyRecord>? companies = null, IReadOnlyDictionary<string, VisaSponsor>? sponsors = null,
        IReadOnlyDictionary<string, GeoPoint>? places = null)
    {
        GeoPoint? PointOf(string place) => MarketSnapshot.Locate(places, place);
        ReconcilePosterTypes(listings);
        Func<string, CompanyRecord?>? lookup = companies is null ? null : name => companies.GetValueOrDefault(Text.PosterKey(name));

        // Each category is analysed on its own: a Python advert is never the same role as a .NET one,
        // a salary is estimated from adverts in the same field, and clustering stays fast as volume grows.
        var byCategory = listings
            .Select(l => (Listing: l, Category: CategoryClassifier.Classify(l)))
            .Where(x => x.Category is not null)
            .GroupBy(x => x.Category!.Key, x => x.Listing)
            .Select(g => (Key: g.Key, Listings: (IReadOnlyList<JobListing>)g.ToList()))
            .ToList();

        var categoryStats = new Dictionary<string, MarketStats>();
        var allClusters = new List<RoleCluster>();
        var prepared = new List<(string Key, RoleCluster Cluster, SalaryEstimate? Typical, PlaceSpread? Spread, bool Sponsored)>();
        foreach (var (key, members) in byCategory)
        {
            var clusters = DuplicateClusterer.Cluster(members, options, key);
            var salaryPool = SalaryEstimator.Prepare(clusters);
            prepared.AddRange(clusters
                .Select(c => (Cluster: c, Typical: SalaryEstimator.Estimate(c.Title, salaryPool), Spread: PlaceSpread.Of(c, PointOf)))
                .Select(x => (key, x.Cluster, x.Typical, x.Spread, sponsors is not null && VisaSponsors.SponsorsRole(x.Cluster, sponsors, lookup))));
            categoryStats[key] = Stats(members, clusters);
            allClusters.AddRange(clusters);
        }

        // Each advertiser's kind over every role, before any is scored (round 4, PR 12): a role's "direct employer" points
        // go only to an advertiser the Advertisers page calls one, not to a job board or a training provider.
        var kinds = AdvertiserTypes.Kinds(prepared.Select(x => (x.Cluster, TrainingScheme.Reason(x.Cluster, x.Spread) is not null)), lookup, now);
        AdvertiserKind KindOf(JobListing advert) =>
            kinds.TryGetValue(Text.PosterKey(advert.Company), out var kind) ? kind : AdvertiserTypes.Plain(advert);
        var roles = prepared.Select(x => new RoleView(
                x.Cluster,
                SignalScorer.Score(x.Cluster, now, lookup, x.Typical, x.Spread, x.Sponsored, KindOf),
                x.Cluster.DisclosedSalary is null ? x.Typical : null,
                Insights.StackOf(x.Cluster, Categories.Find(x.Key)!.Skills),
                sponsors is null ? null : VisaChecks.For(x.Cluster, x.Sponsored),
                x.Spread))
            .ToList();

        var classified = byCategory.SelectMany(g => g.Listings).ToList();
        var ordered = roles.OrderByDescending(r => r.Cluster.Listings.Count).ThenByDescending(r => r.Cluster.LastSeenAt).ToList();
        return new MarketSnapshot(now, Stats(classified, allClusters), ordered, categoryStats, companies, sponsors)
        {
            Places = places ?? new Dictionary<string, GeoPoint>(),
            AdvertiserKinds = kinds,
        };
    }

    private static MarketStats Stats(IReadOnlyList<JobListing> listings, IReadOnlyList<RoleCluster> clusters)
    {
        var total = listings.Count;
        // One advert mirrored on two job boards is one advert, not a duplicate of itself.
        var adverts = clusters.Sum(c => c.DistinctAdverts);
        return new MarketStats(
            TotalListings: total,
            UniqueRoles: clusters.Count,
            DuplicateShare: adverts == 0 ? 0 : 1 - (double)clusters.Count / adverts,
            AgencyShare: total == 0 ? 0 : (double)listings.Count(l => l.PosterType == PosterType.Agency) / total,
            HiddenSalaryShare: total == 0 ? 0 : (double)listings.Count(l => !l.HasDisclosedSalary) / total,
            RepostedRoles: clusters.Count(c => c.RepostCount > 0),
            MultiAgencyRoles: clusters.Count(c => c.AgencyPosterCount >= 2));
    }

    /// <summary>
    /// Reed says whether each advert came from an agency or the employer; aggregators such as
    /// Adzuna don't, so their adverts are guessed from the company name. Where Reed has already
    /// classified an advertiser, its answer is used for that advertiser's adverts on every board.
    /// </summary>
    public static void ReconcilePosterTypes(IReadOnlyList<JobListing> listings)
    {
        var known = listings
            .Where(l => l.Source == JobSource.Reed && l.PosterType != PosterType.Unknown)
            .GroupBy(l => Text.PosterKey(l.Company))
            .Where(g => g.Key.Length > 0)
            .ToDictionary(g => g.Key, g => g.CountBy(l => l.PosterType).MaxBy(kv => kv.Value).Key);

        foreach (var l in listings)
        {
            if (l.Source != JobSource.Reed && known.TryGetValue(Text.PosterKey(l.Company), out var type))
                l.PosterType = type;
        }
    }
}
