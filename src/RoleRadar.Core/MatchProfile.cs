using System.Text.Json.Serialization;

namespace RoleRadar.Core;

/// <summary>
/// What a visitor is looking for (F6, #36), kept only in their own browser. Every part is optional: a part left blank
/// plays no part in matching. <paramref name="Near"/> is the place already looked up when the profile was saved, so
/// matching never looks it up again; a full postcode is never kept (<see cref="VisitorLocation"/>).
/// </summary>
/// <param name="Skills">Skills they have, from <see cref="SkillNeeds.Vocabulary"/>.</param>
/// <param name="Level">Their experience level; never <see cref="Seniority.Unknown"/>.</param>
/// <param name="MinSalary">The lowest yearly salary they'd take, in pounds.</param>
/// <param name="MinDayRate">The lowest contract day rate they'd take, in pounds.</param>
/// <param name="Radius">Miles from <paramref name="Near"/>: one of <see cref="RoleQuery.RadiusOptions"/>.</param>
/// <param name="Modes">Working patterns they'd accept; never <see cref="WorkMode.Unknown"/>.</param>
/// <param name="Titles">Job titles they're after, such as "Data Engineer".</param>
/// <param name="Levels">Levels they'd take, such as Junior and Mid (round 3, PR 04). Profiles saved before this have
/// <paramref name="Level"/> instead; <see cref="Clean"/> moves it here.</param>
/// <param name="MustHaves">Parts a role must meet: one it misses shows "Doesn't meet your must-haves" and sorts last.</param>
public sealed record MatchProfile(
    IReadOnlyList<string>? Skills = null,
    Seniority? Level = null,
    decimal? MinSalary = null,
    decimal? MinDayRate = null,
    VisitorLocation? Near = null,
    int? Radius = null,
    IReadOnlyList<WorkMode>? Modes = null,
    IReadOnlyList<string>? Titles = null,
    IReadOnlyList<Seniority>? Levels = null,
    IReadOnlyList<MatchPart>? MustHaves = null)
{
    /// <summary>The levels to match on: <see cref="Levels"/>, or the single <see cref="Level"/> an older profile kept.</summary>
    [JsonIgnore] public IReadOnlyList<Seniority> AllLevels => Levels is { Count: > 0 } levels ? levels : Level is { } one ? [one] : [];

    public const int MaxSkills = 40, MaxTitles = 5, MaxTitleLength = 60;
    public const decimal MaxSalary = 1_000_000, MaxDayRate = 5_000;

    [JsonIgnore] public int RadiusMiles => Radius ?? RoleQuery.DefaultRadius;

    /// <summary>Nothing filled in: there's nothing to match on.</summary>
    [JsonIgnore] public bool IsEmpty => Skills is not { Count: > 0 } && AllLevels.Count == 0 && MinSalary is null && MinDayRate is null && Near is null
                           && Modes is not { Count: > 0 } && Titles is not { Count: > 0 };

    /// <summary>
    /// The profile made safe to keep and use: skills kept only when Role Radar reads them (under its spelling), at most
    /// <see cref="MaxSkills"/>; titles trimmed, repeats dropped, at most <see cref="MaxTitles"/> of
    /// <see cref="MaxTitleLength"/> characters; pay above zero and within reason; a radius from the offered list;
    /// unknown levels and patterns dropped. A profile read back from the browser goes through this too, as anyone can
    /// edit it there.
    /// </summary>
    public static MatchProfile Clean(MatchProfile? p)
    {
        if (p is null) return new();
        var skills = (p.Skills ?? []).Select(s => SkillNeeds.Vocabulary.FirstOrDefault(v => v.Name.Equals(s?.Trim(), StringComparison.OrdinalIgnoreCase))?.Name)
            .OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxSkills).ToList();
        var titles = (p.Titles ?? []).Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim() is var x && x.Length > MaxTitleLength ? x[..MaxTitleLength].Trim() : t.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxTitles).ToList();
        var modes = (p.Modes ?? []).Where(m => m != WorkMode.Unknown && Enum.IsDefined(m)).Distinct().Order().ToList();
        var levels = p.AllLevels.Where(l => l != Seniority.Unknown && Enum.IsDefined(l)).Distinct().Order().ToList();
        var must = (p.MustHaves ?? []).Where(Enum.IsDefined).Distinct().Order().ToList();
        return new(
            skills.Count > 0 ? skills : null,
            null,
            Pay(p.MinSalary, MaxSalary),
            Pay(p.MinDayRate, MaxDayRate),
            p.Near is { Label.Length: > 0 and <= 100 } near && Math.Abs(near.Point.Latitude) <= 90 && Math.Abs(near.Point.Longitude) <= 180 ? near : null,
            p.Near is not null && p.Radius is { } r && RoleQuery.RadiusOptions.Contains(r) ? r : null,
            modes.Count > 0 ? modes : null,
            titles.Count > 0 ? titles : null,
            levels.Count > 0 ? levels : null,
            must.Count > 0 ? must : null);
    }

    /// <summary>The skills to offer on the profile form: those the most roles list in their stack, most first.</summary>
    public static IReadOnlyList<string> SkillsToOffer(IEnumerable<RoleView> roles, int max) =>
        roles.SelectMany(r => (r.Stack ?? []).Distinct(StringComparer.OrdinalIgnoreCase))
            .CountBy(s => s, StringComparer.OrdinalIgnoreCase).OrderByDescending(c => c.Value).ThenBy(c => c.Key, StringComparer.Ordinal)
            .Select(c => c.Key).Take(max).ToList();

    /// <summary>Titles typed as one line, separated by commas.</summary>
    public static IReadOnlyList<string> SplitTitles(string? text) =>
        (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static decimal? Pay(decimal? value, decimal max) => value is { } v && v > 0 && v <= max ? Math.Round(v) : null;
}
