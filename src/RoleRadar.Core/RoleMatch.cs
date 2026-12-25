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
public sealed record RoleMatch(int Score, IReadOnlyList<MatchReason> Reasons)
{
    /// <summary>The parts the role doesn't state, which count as half.</summary>
    public IEnumerable<MatchReason> NotStated => Reasons.Where(r => r.State == MatchState.NotStated);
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

    /// <summary>The match; null when the profile has nothing to match on.</summary>
    /// <param name="pointOf">Locates the role's places (<see cref="MarketSnapshot.PointOf"/>), for the distance part.</param>
    public static RoleMatch? Of(MatchProfile profile, RoleView role, Func<string, GeoPoint?> pointOf)
    {
        var reasons = new[] { Skills(profile, role), Pay(profile, role), Level(profile, role), Distance(profile, role, pointOf), Pattern(profile, role), Title(profile, role) }
            .OfType<MatchReason>().ToList();
        if (reasons.Count == 0) return null;
        var score = reasons.Sum(r => r.Weight * r.Fraction) / reasons.Sum(r => r.Weight) * 100;
        return new((int)Math.Round(score, MidpointRounding.AwayFromZero), reasons);
    }

    private static MatchReason Reason(MatchPart part, MatchState state, string text, double? fraction = null) =>
        new(part, state, text, Weights[part], fraction ?? state switch { MatchState.Met => 1, MatchState.Partly => Half, MatchState.NotStated => Half, _ => 0 });

    private static MatchReason? Skills(MatchProfile profile, RoleView role)
    {
        if (profile.Skills is not { Count: > 0 } mine) return null;
        var asked = (role.Stack ?? []).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (asked.Count == 0) return Reason(MatchPart.Skills, MatchState.NotStated, "Skills not stated in its adverts");
        var missing = asked.Where(s => !mine.Contains(s, StringComparer.OrdinalIgnoreCase)).ToList();
        var have = asked.Count - missing.Count;
        var named = missing.Count == 0 ? "" : $" (not {string.Join(", ", missing.Take(MissingSkillsNamed))}{(missing.Count > MissingSkillsNamed ? " and more" : "")})";
        return have == asked.Count ? Reason(MatchPart.Skills, MatchState.Met, asked.Count == 1 ? "You have its one skill" : $"You have all {asked.Count} of its skills")
            : have == 0 ? Reason(MatchPart.Skills, MatchState.Missed, $"You have none of its {asked.Count} skills{named}")
            : Reason(MatchPart.Skills, MatchState.Partly, $"You have {have} of its {asked.Count} skills{named}", (double)have / asked.Count);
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
        if (profile.Level is not { } mine) return null;
        var level = role.Cluster.Seniority;
        if (level == Seniority.Unknown) return Reason(MatchPart.Level, MatchState.NotStated, "Level not stated");
        var gap = (int)level - (int)mine;
        return gap switch
        {
            0 => Reason(MatchPart.Level, MatchState.Met, $"{level}, your level"),
            1 or -1 => Reason(MatchPart.Level, MatchState.Partly, $"{level}, one level {(gap > 0 ? "above" : "below")} yours"),
            _ => Reason(MatchPart.Level, MatchState.Missed, $"{level}, {Math.Abs(gap)} levels {(gap > 0 ? "above" : "below")} yours"),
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
        return d.Miles <= radius ? Reason(MatchPart.Distance, MatchState.Met, $"{text}, within your {radius} miles")
            : d.Miles <= radius * 2 ? Reason(MatchPart.Distance, MatchState.Partly, $"{text}, beyond your {radius} miles")
            : Reason(MatchPart.Distance, MatchState.Missed, $"{text}, well beyond your {radius} miles");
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
            .Select(t => (t.Title, Share: (double)t.Want.Count(tokens.Contains) / t.Want.Count))
            .OrderByDescending(t => t.Share).FirstOrDefault();
        return best.Title is null ? null
            : best.Share >= 1 ? Reason(MatchPart.Title, MatchState.Met, $"Matches “{best.Title}”")
            : best.Share >= Half ? Reason(MatchPart.Title, MatchState.Partly, $"Close to “{best.Title}”")
            : Reason(MatchPart.Title, MatchState.Missed, "Not one of your job titles");
    }
}
