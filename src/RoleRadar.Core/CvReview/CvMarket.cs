namespace RoleRadar.Core;

/// <summary>
/// The market match (round 3, CV4): the benchmark for a target from live roles, and a CV scored against it. Only skills
/// Role Radar reads in adverts are counted, and a missing one is only ever suggested as "if you've used it, say where".
/// </summary>
public static class CvMarket
{
    /// <summary>Below this many roles naming a skill, the benchmark isn't shown: too few to say what the market asks.</summary>
    public const int MinRoles = 30;

    /// <summary>How many of the most-asked essential skills the CV is matched on.</summary>
    public const int TopSkills = 10;

    /// <summary>
    /// What a mention is worth: in the latest job's bullets 1, an earlier job's 0.85, only listed (skills section,
    /// profile) 0.6. Recruiters look for a skill in use, not only in a list.
    /// </summary>
    public const double LatestJobCredit = 1, EarlierJobCredit = 0.85, ListedCredit = 0.6;

    /// <summary>At or above this share the check passes.</summary>
    public const double PassShare = 0.6;

    /// <summary>
    /// Under this market score (out of 100) the CV is written for a different kind of job (round 4, PR 11): the grade is
    /// capped at <see cref="DifferentJobCap"/>, the top of a D.
    /// </summary>
    public const int DifferentJobScore = 20, DifferentJobCap = 54;

    /// <summary>
    /// The benchmark from these roles (already narrowed to a category and area), at a level when one is given. Shares are
    /// counted over the roles that name at least one skill, since a read advert naming none says nothing about skills
    /// (round 4, PR 11), and another stack's language is left out: C++ turns up in .NET adverts, but isn't a .NET skill.
    /// </summary>
    public static CvBenchmark Benchmark(IEnumerable<RoleView> roles, string? category, Seniority? level, DateOnly asOf)
    {
        var live = roles.Where(r => level is null || r.Cluster.Seniority == level).ToList();
        var read = live.Where(r => SkillNeeds.IsRead(r.Cluster)).ToList();
        var naming = read.Where(r => SkillNeeds.For(r.Cluster) is { } s && (s.Essential.Count > 0 || s.NiceToHave.Count > 0)).ToList();
        var target = Categories.Find(category);
        var skills = naming.Count < MinRoles
            ? []
            : naming.SelectMany(r => SkillNeeds.For(r.Cluster).Essential.Distinct())
                .Where(s => target is null || !Categories.BelongsElsewhere(s, target))
                .GroupBy(s => s)
                .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
                .Take(TopSkills)
                .Select(g => new CvBenchmarkSkill(g.Key, g.Count(), (double)g.Count() / naming.Count))
                .ToList();
        return new CvBenchmark(category, level, live.Count, read.Count, naming.Count, skills, asOf);
    }

    /// <summary>The CV against the benchmark; null when the benchmark has too few roles to say.</summary>
    public static CvMarketMatch? Match(CvReading cv, CvBenchmark benchmark, DateOnly today)
    {
        if (!benchmark.Enough || benchmark.Skills.Count == 0) return null;
        var jobs = CvEvidence.Jobs(cv, today);
        // The latest job by end date, so an ongoing job counts as latest above a finished one that started later (round 4, PR 09).
        IReadOnlyList<string> latest = CvJob.Latest(jobs)?.Bullets ?? (jobs.Count > 0 ? jobs[0].Bullets : []);
        // Only what the CV claims counts (round 4, PR 03): not skills it says it lacks or is learning, and a bullet that is
        // only a list of skills shows them listed, not used.
        var inLatest = Named(CvClaims.UsedInJobs(latest));
        var inJobs = Named(CvClaims.UsedInJobs(jobs.SelectMany(j => j.Bullets)));
        var (claimed, learning) = CvClaims.Split(cv.Lines);
        var anywhere = Named(claimed);
        var learningOnly = Named(learning);
        var matches = benchmark.Skills.Select(s => new CvSkillMatch(s,
            inLatest.Contains(s.Skill) ? CvSkillUse.LatestJob
            : inJobs.Contains(s.Skill) ? CvSkillUse.EarlierJob
            : anywhere.Contains(s.Skill) ? CvSkillUse.Listed
            : learningOnly.Contains(s.Skill) ? CvSkillUse.Learning
            : CvSkillUse.Missing)).ToList();
        // Each skill weighs its share of roles (round 4, PR 11): missing C# (asked in 44% of .NET roles) costs far more
        // than missing one asked in 6%.
        var share = matches.Sum(m => m.Skill.Share * Credit(m.Use)) / matches.Sum(m => m.Skill.Share);
        var shown = matches.Count(m => m.Use is not (CvSkillUse.Missing or CvSkillUse.Learning));
        var inUse = matches.Count(m => m.Use is CvSkillUse.LatestJob or CvSkillUse.EarlierJob);
        var check = new CvCheck("market", CvPart.MarketMatch, share >= PassShare ? CvCheckStatus.Pass : CvCheckStatus.Fix,
            "The skills this market asks for",
            $"{shown} of the {matches.Count} most-asked essential skills appear in your CV, {inUse} of them inside a job.",
            $"Counted from {benchmark.RolesNamingSkills:N0} live roles whose adverts name at least one skill (of {benchmark.RolesRead:N0} read for skills), on {benchmark.AsOf:d MMM yyyy}. Each skill counts by how often it's asked for. The National Careers Service advises using keywords from the job description, which applicant tracking software looks for.",
            CvSource.NationalCareersService);
        return new CvMarketMatch(benchmark, matches, share, check);
    }

    private static double Credit(CvSkillUse use) => use switch
    {
        CvSkillUse.LatestJob => LatestJobCredit,
        CvSkillUse.EarlierJob => EarlierJobCredit,
        CvSkillUse.Listed => ListedCredit,
        _ => 0,
    };

    private static HashSet<string> Named(IEnumerable<string> lines) => [.. SkillNeeds.Named(string.Join('\n', lines))];
}
