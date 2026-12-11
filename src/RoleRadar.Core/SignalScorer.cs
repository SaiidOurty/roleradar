namespace RoleRadar.Core;

/// <summary>
/// Turns what we know about a role into a 0-100 "signal" score: how likely the
/// advert is a real, open role worth applying to. Every point deducted comes with
/// a human-readable flag so the score is never a black box.
/// </summary>
public static class SignalScorer
{
    public const int Baseline = 75;
    public const int StaleAfterDays = 45;
    public const int FreshWithinDays = 7;

    /// <param name="companies">Companies House records by advertiser name, when checks are switched on.</param>
    public static RoleSignal Score(RoleCluster cluster, DateTimeOffset now, Func<string, CompanyRecord?>? companies = null)
    {
        var flags = new List<SignalFlag>();
        var score = Baseline;

        if (cluster.HasDirectEmployer)
        {
            score += 10;
            flags.Add(new("direct-employer", FlagSeverity.Positive,
                "Advertised directly by the employer."));
        }
        else if (cluster.AgencyPosterCount > 0)
        {
            score -= 10;
            flags.Add(new("agency-only", FlagSeverity.Info,
                "Only advertised by agencies, so the end client isn't named."));
        }

        if (cluster.AgencyPosterCount >= 2)
        {
            score -= Math.Min(15, 5 * (cluster.AgencyPosterCount - 1));
            flags.Add(new("multi-agency", FlagSeverity.Warning,
                $"The same role is advertised by {cluster.AgencyPosterCount} different agencies. " +
                (cluster.HasDirectEmployer
                    ? "The employer also advertises it directly, so apply to them."
                    : "Apply once, through one of them, or you may be put forward twice.")));
        }

        var places = cluster.Locations;
        if (places.Count >= 2)
        {
            var shown = string.Join(", ", places.Take(4)) + (places.Count > 4 ? $" and {places.Count - 4} more" : "");
            flags.Add(new("multi-location", FlagSeverity.Info,
                $"The same advert is listed under {places.Count} locations ({shown}). It's one job, often remote or hybrid, " +
                "spread across towns to appear in more searches."));
        }

        var reposts = cluster.RepostCount;
        if (reposts > 0)
        {
            score -= Math.Min(35, 15 * reposts);
            flags.Add(new("reposted", reposts >= 2 ? FlagSeverity.High : FlagSeverity.Warning,
                reposts == 1
                    ? "Re-posted once as a new advert, which resets its 'posted' date."
                    : $"Re-posted {reposts} times as new adverts, a common ghost-job pattern."));
        }

        var ageDays = (now - cluster.FirstAdvertisedAt).TotalDays;
        if (ageDays > StaleAfterDays)
        {
            score -= 20;
            flags.Add(new("long-running", FlagSeverity.Warning,
                $"First advertised {(int)ageDays} days ago and still advertised."));
        }
        else if (ageDays <= FreshWithinDays)
        {
            score += 5;
            flags.Add(new("fresh", FlagSeverity.Positive, "First advertised in the last week."));
        }

        if (cluster.DisclosedSalary is null)
        {
            score -= 10;
            flags.Add(new("hidden-salary", FlagSeverity.Info,
                "No advert for this role states a salary."));
        }

        if (companies is not null)
        {
            foreach (var (flag, penalty) in CompanyChecks.Flags(cluster, companies, now))
            {
                score -= penalty;
                flags.Add(flag);
            }
        }

        var scamFlags = cluster.Listings
            .SelectMany(l => ScamDetector.Check($"{l.Title}\n{l.Description}"))
            .DistinctBy(f => f.Code)
            .ToList();
        foreach (var f in scamFlags)
        {
            score -= f.Severity switch { FlagSeverity.High => 40, FlagSeverity.Warning => 15, _ => 5 };
            flags.Add(f);
        }

        score = Math.Clamp(score, 0, 100);
        var verdict = score switch
        {
            >= 70 => Verdict.LikelyReal,
            >= 40 => Verdict.MixedSignals,
            _ => Verdict.TreatWithCaution,
        };
        return new RoleSignal(score, verdict, flags);
    }
}
