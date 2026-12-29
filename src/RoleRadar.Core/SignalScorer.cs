namespace RoleRadar.Core;

/// <summary>
/// Turns what we know about a role into a 0-100 "signal" score: how likely the
/// advert is a real, open role worth applying to. Every point added or deducted comes with
/// a human-readable flag carrying those points, so the score is never a black box.
/// </summary>
public static class SignalScorer
{
    public const int Baseline = 75;
    public const int StaleAfterDays = 45;

    /// <summary>Points off when one advertiser lists the role in many places (<see cref="PlaceSpread"/>).</summary>
    public const int ManyPlacesPenalty = 10;

    public const int FreshWithinDays = 7;

    /// <summary>
    /// Points off when only agencies advertise the role, so the end client isn't named. #168 made it 5 so a clean agency
    /// advert scored "Likely real", which left 71% of live roles there; fix prompt round 2 (PR 6) asked for a spread
    /// nearer 40% Likely real, 45% Mixed, 15% Caution, with no named employer counting against a role. Back at 10, a clean
    /// agency advert is "Mixed signals" unless something speaks for it (new this week, a sponsor licence).
    /// </summary>
    public const int AgencyOnlyPenalty = 10;

    /// <summary>One advert text listed in more than this many places is a concern (fix prompt round 2, PR 6).</summary>
    public const int CopiedPlacesAbove = 5;

    /// <summary>Points off for one advert text copied into more than <see cref="CopiedPlacesAbove"/> places.</summary>
    public const int CopiedPenalty = 10;

    /// <summary>Points off for a contract that states no rate ("DOE", "competitive"), on top of the hidden-pay points.</summary>
    public const int ContractNoRatePenalty = 10;

    /// <summary>Points for an employer on the visa sponsor register: the Home Office has checked it is a real business.</summary>
    public const int SponsorPoints = 5;

    /// <summary>Most points off for re-posts: 15 each, so three or more re-posts cost 45 (it was 35, reached at three).</summary>
    public const int MaxRepostPenalty = 45;

    /// <summary>
    /// Verdict bands (#168): no concern is "Likely real"; one or two concerns (no named employer, hidden pay) are "Mixed
    /// signals"; a heavier pattern (a re-post or a long run on top of an unnamed employer, several re-posts) or a scam
    /// sign is "Treat with caution". Mixed starts at 55 since fix prompt round 2 (PR 6): at 50 an agency advert re-posted
    /// once was still "Mixed".
    /// </summary>
    public const int LikelyRealFrom = 70;
    public const int MixedSignalsFrom = 55;

    /// <param name="companies">Companies House records by advertiser name, when checks are switched on.</param>
    /// <param name="typicalPay">Pay for similar roles in the same field, to spot pay that looks too good to be true.</param>
    /// <param name="spread">Set when one advertiser lists the role in many places (<see cref="PlaceSpread"/>).</param>
    /// <param name="sponsor">The employer behind an advert holds a visa sponsor licence (<see cref="VisaSponsors.SponsorsRole"/>).</param>
    /// <param name="kindOf">
    /// The kind of advertiser behind each advert (<see cref="MarketSnapshot.KindOf"/>, round 4, PR 12); null trusts the job
    /// board's own flag, less known job boards (<see cref="AdvertiserTypes.Plain"/>).
    /// </param>
    public static RoleSignal Score(RoleCluster cluster, DateTimeOffset now, Func<string, CompanyRecord?>? companies = null,
        SalaryEstimate? typicalPay = null, PlaceSpread? spread = null, bool sponsor = false, Func<JobListing, AdvertiserKind>? kindOf = null)
    {
        kindOf ??= AdvertiserTypes.Plain;
        var direct = cluster.Listings.Any(l => kindOf(l) == AdvertiserKind.DirectEmployer);
        var flags = new List<SignalFlag>();
        void Add(string code, FlagSeverity severity, int points, string message) => flags.Add(new(code, severity, message, points));

        if (direct)
            Add("direct-employer", FlagSeverity.Positive, +10, "Advertised directly by the employer.");
        else if (cluster.AgencyPosterCount > 0)
            Add("agency-only", FlagSeverity.Info, -AgencyOnlyPenalty, "Only advertised by agencies, so the end client isn't named.");

        if (cluster.AgencyPosterCount >= 2)
        {
            Add("multi-agency", FlagSeverity.Warning, -Math.Min(15, 5 * (cluster.AgencyPosterCount - 1)),
                $"The same role is advertised by {cluster.AgencyPosterCount} different agencies. " +
                (direct
                    ? "The employer also advertises it directly, so apply to them."
                    : "Apply once, through one of them, or you may be put forward twice."));
        }

        var places = cluster.Locations;
        if (spread is not null)
        {
            Add("many-places", FlagSeverity.Warning, -ManyPlacesPenalty,
                $"{spread.Advertiser} lists this role in {spread.Places} places. One advert copied into many towns is common " +
                "for training schemes and for gathering CVs, so check there is a real job where you are.");
        }
        else if (PlaceSpread.CopiedPlaces(cluster) is var copied and > CopiedPlacesAbove)
        {
            Add("copied-advert", FlagSeverity.Warning, -CopiedPenalty,
                $"The same advert text is listed in {copied} places. One job copied into many towns is common for gathering " +
                "CVs, so check there is a real job where you are.");
        }
        else if (places.Count >= 2)
        {
            var shown = string.Join(", ", places.Take(4)) + (places.Count > 4 ? $" and {places.Count - 4} more" : "");
            Add("multi-location", FlagSeverity.Info, 0,
                $"The same advert is listed under {places.Count} locations ({shown}). It's one job, often remote or hybrid, " +
                "spread across towns to appear in more searches.");
        }

        var reposts = cluster.RepostCount;
        if (reposts > 0)
        {
            Add("reposted", reposts >= 2 ? FlagSeverity.High : FlagSeverity.Warning, -Math.Min(MaxRepostPenalty, 15 * reposts),
                reposts == 1
                    ? "Re-posted once as a new advert, which resets its 'posted' date."
                    : $"Re-posted {reposts} times as new adverts, a common ghost-job pattern.");
        }

        var ageDays = (now - cluster.FirstAdvertisedAt).TotalDays;
        if (ageDays > StaleAfterDays)
            Add("long-running", FlagSeverity.Warning, -20, $"First advertised {(int)ageDays} days ago and still advertised.");
        else if (ageDays <= FreshWithinDays)
            Add("fresh", FlagSeverity.Positive, +5, "First advertised in the last week.");

        if (cluster.DisclosedSalary is null)
            Add("hidden-salary", FlagSeverity.Info, -10, "No advert for this role states a salary.");
        if (cluster.DisclosedSalary is null && cluster.Arrangement.Contract)
            Add("contract-no-rate", FlagSeverity.Warning, -ContractNoRatePenalty,
                "A contract with no day rate stated (\"DOE\" or none at all). Contractors are usually told the rate up front.");

        if (sponsor)
            Add("visa-sponsor", FlagSeverity.Positive, +SponsorPoints, "The employer is on the Home Office register of visa sponsors.");

        if (companies is not null)
            flags.AddRange(CompanyChecks.Flags(cluster, companies, now, kindOf).Select(x => x.Flag with { Points = -x.Penalty }));

        flags.AddRange(cluster.Listings
            .SelectMany(ScamDetector.ForListing)
            .DistinctBy(f => f.Code));
        if (ScamDetector.UnrealisticPay(cluster, typicalPay) is { } tooGood) flags.Add(tooGood);
        if (TrainingScheme.Flag(cluster, spread) is { } scheme) flags.Insert(0, scheme);   // a label first, not a penalty

        var score = Math.Clamp(Baseline + flags.Sum(f => f.Points), 0, 100);
        return new RoleSignal(score, VerdictFor(score), flags);
    }

    /// <summary>The verdict a score gets, by the bands above.</summary>
    public static Verdict VerdictFor(int score) => score switch
    {
        >= LikelyRealFrom => Verdict.LikelyReal,
        >= MixedSignalsFrom => Verdict.MixedSignals,
        _ => Verdict.TreatWithCaution,
    };
}
