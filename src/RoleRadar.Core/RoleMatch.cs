namespace RoleRadar.Core;

/// <summary>The parts of a match, with their weights out of 100 (F6, #36).</summary>
public enum MatchPart { Skills, Pay, Level, Distance, WorkPattern, Title }

/// <summary>How one part went: the role meets it, partly, not at all, or doesn't say.</summary>
public enum MatchState { Met, Partly, Missed, NotStated }

/// <summary>One part of a match: how it went, why in words, and what it was worth.</summary>
/// <param name="Fraction">0 to 1: how much of <paramref name="Weight"/> the role earned (a half when not stated).</param>
public sealed record MatchReason(MatchPart Part, MatchState State, string Text, int Weight, double Fraction);

/// <summary>
/// How well a role suits one visitor, from 0 to 100, with a reason per part (F6, #36). This is not the signal score:
/// that says how real a role looks, this how well it suits someone. They're never combined.
/// </summary>
/// <param name="MustHavesMissed">Parts the visitor marked as must-haves that the role misses (round 3, PR 04).</param>
public sealed record RoleMatch(int Score, IReadOnlyList<MatchReason> Reasons, IReadOnlyList<MatchPart>? MustHavesMissed = null)
{
    /// <summary>The parts the role doesn't state, which count as half.</summary>
    public IEnumerable<MatchReason> NotStated => Reasons.Where(r => r.State == MatchState.NotStated);

    /// <summary>The role misses something the visitor said they must have.</summary>
    public bool MissesMustHave => MustHavesMissed is { Count: > 0 };

    /// <summary>An office or hybrid role beyond the visitor's radius: its score is capped at <see cref="RoleMatching.OutsideAreaCap"/>.</summary>
    public bool OutsideArea => Reasons.Any(r => r.Part == MatchPart.Distance && r.State == MatchState.Missed);

    /// <summary>What "Best match first" sorts on: the score, with roles missing a must-have below every other.</summary>
    public int Rank => MissesMustHave ? Score - 1_000 : Score;
}

/// <summary>
/// The match rule: plain and explainable. Each part the visitor filled in is scored, weighted
/// (<see cref="Weights"/>) and explained; parts they left blank don't count at all. A part the role doesn't state
/// counts as half and says "not stated", so missing information neither lifts a role to the top nor sinks it.
/// </summary>
public static class RoleMatching
{
    public static readonly IReadOnlyDictionary<MatchPart, int> Weights = new Dictionary<MatchPart, int>
    {
        [MatchPart.Skills] = 30, [MatchPart.Pay] = 20, [MatchPart.Level] = 15, [MatchPart.Distance] = 15, [MatchPart.WorkPattern] = 10, [MatchPart.Title] = 10,
    };

    private const double Half = 0.5;
    private const int MissingSkillsNamed = 3;

    /// <summary>The most an office or hybrid role beyond the visitor's radius can score (round 3, PR 04).</summary>
    public const int OutsideAreaCap = 40;

    /// <summary>Known skills a role needs for "you have all its skills" to earn full marks: one named skill says little.</summary>
    public const int SkillsForFullMarks = 3;

    /// <summary>Title words that say nothing about the job on their own (after <see cref="Text.TitleTokens"/>).</summary>
    private static readonly HashSet<string> GenericTitleWords = new(StringComparer.Ordinal)
        { "dev", "senior", "junior", "mid", "lead", "principal", "staff", "head", "trainee", "associate", "apprentice", "level" };

    /// <summary>The match; null when the profile has nothing to match on.</summary>
    /// <param name="pointOf">Locates the role's places (<see cref="MarketSnapshot.PointOf"/>), for the distance part.</param>
    public static RoleMatch? Of(MatchProfile profile, RoleView role, Func<string, GeoPoint?> pointOf)
    {
        var reasons = new[] { Skills(profile, role), Pay(profile, role), Level(profile, role), Distance(profile, role, pointOf), Pattern(profile, role), Title(profile, role) }
            .OfType<MatchReason>().ToList();
        if (reasons.Count == 0) return null;
        var score = (int)Math.Round(reasons.Sum(r => r.Weight * r.Fraction) / reasons.Sum(r => r.Weight) * 100, MidpointRounding.AwayFromZero);
        // Beyond the radius is a dealbreaker for a role you'd have to travel to, however well the rest fits.
        if (reasons.Any(r => r.Part == MatchPart.Distance && r.State == MatchState.Missed)) score = Math.Min(score, OutsideAreaCap);
        var mustHaves = profile.MustHaves is { Count: > 0 } must
            ? reasons.Where(r => r.State == MatchState.Missed && must.Contains(r.Part)).Select(r => r.Part).ToList()
            : [];
        return new(score, reasons, mustHaves.Count > 0 ? mustHaves : null);
    }

    private static MatchReason Reason(MatchPart part, MatchState state, string text, double? fraction = null) =>
        new(part, state, text, Weights[part], fraction ?? state switch { MatchState.Met => 1, MatchState.Partly => Half, MatchState.NotStated => Half, _ => 0 });

    private static MatchReason? Skills(MatchProfile profile, RoleView role)
    {
        if (profile.Skills is not { Count: > 0 } mine) return null;
        // Skills guessed from the title alone ("React" in "Senior React Developer") say too little to score on: only skills
        // read from the advert itself count (round 3, PR 04).
        var source = RoleFactSources.For(role.Cluster).Skills;
        if (source == FactSource.NotRead) return Reason(MatchPart.Skills, MatchState.NotStated, "Skills not known yet: its advert hasn't been read in full");
        // The essential skills its full adverts ask for (round 4, PR 04): the short list found in the title and snippet named
        // one skill where the advert named five. Nice-to-haves are mentioned, never deducted.
        var needs = source == FactSource.Advert ? SkillNeeds.For(role.Cluster) : RoleSkills.None;
        var asked = needs.Essential;
        var extra = NiceToHave(mine, needs.NiceToHave);
        if (asked.Count == 0) return Reason(MatchPart.Skills, MatchState.NotStated, $"No essential skills named in its adverts{extra}");
        var missing = asked.Where(s => !mine.Contains(s, StringComparer.OrdinalIgnoreCase)).ToList();
        var have = asked.Count - missing.Count;
        var named = missing.Count == 0 ? "" : $" (not {string.Join(", ", missing.Take(MissingSkillsNamed))}{(missing.Count > MissingSkillsNamed ? " and more" : "")})";
        if (have == asked.Count && asked.Count < SkillsForFullMarks)
            return Reason(MatchPart.Skills, MatchState.Partly,
                $"You have {(asked.Count == 1 ? "the one essential skill" : "both essential skills")} it names, but too few are known to be sure{extra}",
                (double)have / SkillsForFullMarks);
        return have == asked.Count ? Reason(MatchPart.Skills, MatchState.Met, $"You have all {asked.Count} of its essential skills{extra}")
            : have == 0 ? Reason(MatchPart.Skills, MatchState.Missed, $"You have none of its {asked.Count} essential skills{named}{extra}")
            : Reason(MatchPart.Skills, MatchState.Partly, $"You have {have} of its {asked.Count} essential skills{named}{extra}", (double)have / Math.Max(asked.Count, SkillsForFullMarks));
    }

    /// <summary>"; nice to have: you have 1 of 3", or nothing when the adverts name none.</summary>
    private static string NiceToHave(IReadOnlyCollection<string> mine, IReadOnlyList<string> nice)
    {
        if (nice.Count == 0) return "";
        var have = nice.Count(s => mine.Contains(s, StringComparer.OrdinalIgnoreCase));
        return $"; nice to have: you have {have} of {nice.Count}";
    }

    private static MatchReason? Pay(MatchProfile profile, RoleView role)
    {
        if (profile.MinSalary is null && profile.MinDayRate is null) return null;
        var pay = SalaryFigure.Of(role);
        if (pay is null) return Reason(MatchPart.Pay, MatchState.NotStated, "Pay not stated");
        if (pay.Basis == PayBasis.Estimated) return Reason(MatchPart.Pay, MatchState.NotStated, $"Pay not stated (Role Radar estimates £{pay.Min:N0} to £{pay.Max:N0} a year)");
        var (min, per) = pay.Period switch { PayPeriod.Year => (profile.MinSalary, "a year"), PayPeriod.Day => (profile.MinDayRate, "a day"), _ => (null, "an hour") };
        if (pay.Period == PayPeriod.Hour) return Reason(MatchPart.Pay, MatchState.NotStated, "Hourly pay, not compared with yours");
        if (min is not { } floor) return null;   // a salary when they only gave a day rate, or the other way: nothing to compare
        var range = $"£{pay.Min:N0} to £{pay.Max:N0} {per}{pay.Label}";
        return pay.Min >= floor ? Reason(MatchPart.Pay, MatchState.Met, $"{range}, at or above your £{floor:N0}")
            : pay.Max >= floor ? Reason(MatchPart.Pay, MatchState.Partly, $"{range}: only the top reaches your £{floor:N0}")
            : Reason(MatchPart.Pay, MatchState.Missed, $"{range}, below your £{floor:N0}");
    }

    private static MatchReason? Level(MatchProfile profile, RoleView role)
    {
        if (profile.AllLevels is not { Count: > 0 } mine) return null;
        var level = role.Cluster.Seniority;
        if (level == Seniority.Unknown) return Reason(MatchPart.Level, MatchState.NotStated, "Level not stated");
        // The nearest of the levels they ticked (Junior and Mid, say).
        var gap = mine.Select(m => (int)level - (int)m).MinBy(Math.Abs);
        return gap switch
        {
            0 => Reason(MatchPart.Level, MatchState.Met, $"{level}, {(mine.Count == 1 ? "your level" : "one of your levels")}"),
            1 or -1 => Reason(MatchPart.Level, MatchState.Partly, $"{level}, one level {(gap > 0 ? "above" : "below")} {(mine.Count == 1 ? "yours" : "the nearest of yours")}"),
            _ => Reason(MatchPart.Level, MatchState.Missed, $"{level}, {Math.Abs(gap)} levels {(gap > 0 ? "above" : "below")} {(mine.Count == 1 ? "yours" : "the nearest of yours")}"),
        };
    }

    private static MatchReason? Distance(MatchProfile profile, RoleView role, Func<string, GeoPoint?> pointOf)
    {
        if (profile.Near is not { } near) return null;
        if (RoleQuery.IsRemote(role)) return Reason(MatchPart.Distance, MatchState.Met, "Remote, so no commute");
        if (role.Spread is not null) return Reason(MatchPart.Distance, MatchState.NotStated, "Advertised in many places, so where it's based isn't clear");
        if (RoleDistance.Nearest(role.Cluster, near.Point, pointOf) is not { } d) return Reason(MatchPart.Distance, MatchState.NotStated, "Where it's based isn't precise enough to measure");
        var radius = profile.RadiusMiles;
        var text = $"{char.ToUpperInvariant(d.Text[0])}{d.Text[1..]} from {near.Label}";
        // Beyond the radius is a miss, not half marks: an office or hybrid role there means a commute you ruled out (round 3, PR 04).
        return d.Miles <= radius ? Reason(MatchPart.Distance, MatchState.Met, $"{text}, within your {radius} miles")
            : Reason(MatchPart.Distance, MatchState.Missed, $"{text}: outside your {radius} miles");
    }

    private static MatchReason? Pattern(MatchProfile profile, RoleView role)
    {
        if (profile.Modes is not { Count: > 0 } modes) return null;
        var mode = role.Cluster.Arrangement.Mode;
        return mode == WorkMode.Unknown ? Reason(MatchPart.WorkPattern, MatchState.NotStated, "Working pattern not stated")
            : modes.Contains(mode) ? Reason(MatchPart.WorkPattern, MatchState.Met, $"{mode}, as you'd like")
            : Reason(MatchPart.WorkPattern, MatchState.Missed, $"{mode}, not one you chose");
    }

    private static MatchReason? Title(MatchProfile profile, RoleView role)
    {
        if (profile.Titles is not { Count: > 0 } titles) return null;
        var tokens = role.Cluster.TitleTokens;
        var best = titles.Select(t => (Title: t, Want: Text.TitleTokens(t)))
            .Where(t => t.Want.Count > 0)
            .Select(t => (t.Title, Share: TitleFit(t.Want, tokens)))
            .OrderByDescending(t => t.Share).FirstOrDefault();
        return best.Title is null ? null
            : best.Share >= 1 ? Reason(MatchPart.Title, MatchState.Met, $"Matches “{best.Title}”")
            : best.Share >= Half ? Reason(MatchPart.Title, MatchState.Partly, $"Close to “{best.Title}”")
            : Reason(MatchPart.Title, MatchState.Missed, "Not one of your job titles");
    }

    /// <summary>
    /// How well a role's title fits a wanted title: 1 is a full match, a half or more is close, less is not one of
    /// theirs. Judged first on the words that say what the job is (round 3, PR 04): "developer" or "senior" alone can't
    /// make "Software Developer" a full match for "Senior React Developer".
    /// <list type="bullet">
    /// <item>All the specific words ("Platform" in "Platform Engineer"): full when every other word is there too, else
    /// close ("Platform Architect").</item>
    /// <item>Some of them: close when at least half are there.</item>
    /// <item>A wanted title of generic words only ("Software Developer"): full only for a title naming nothing more
    /// specific, else at most close.</item>
    /// </list>
    /// </summary>
    public static double TitleFit(IReadOnlySet<string> want, IReadOnlySet<string> role)
    {
        var overall = (double)want.Count(role.Contains) / want.Count;
        var specific = want.Where(w => !GenericTitleWords.Contains(w)).ToList();
        if (specific.Count == 0) return role.All(GenericTitleWords.Contains) ? overall : Math.Min(overall, Half);
        var specificShare = (double)specific.Count(role.Contains) / specific.Count;
        return specificShare >= 1 ? Math.Max(overall, Half) : specificShare * 0.99;
    }
}
