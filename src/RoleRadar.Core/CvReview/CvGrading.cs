namespace RoleRadar.Core;

/// <summary>
/// The grading (round 3, CV5): plain and explainable. Within a part, each check that passes earns its share and each
/// fix earns nothing; notes aren't graded. The market match part is the share the CV earned against the benchmark. The
/// overall score weighs the parts (<see cref="Weights"/>) over those that could be graded, so a part that can't be
/// graded (no target, too few roles) neither lifts nor sinks it.
/// </summary>
public static class CvGrading
{
    public static readonly IReadOnlyDictionary<CvPart, int> Weights = new Dictionary<CvPart, int>
    {
        [CvPart.Readable] = 20, [CvPart.MarketMatch] = 35, [CvPart.Evidence] = 25, [CvPart.UkConventions] = 20,
    };

    /// <summary>The lowest score for each letter; below the last is E.</summary>
    public static readonly IReadOnlyList<(int From, char Letter)> Letters = [(85, 'A'), (70, 'B'), (55, 'C'), (40, 'D')];

    public const int TopFixCount = 3;

    public static CvGrade Of(IReadOnlyList<CvCheck> checks, CvMarketMatch? market)
    {
        var parts = Weights.Keys.Order().Select(part =>
        {
            double? fraction = part == CvPart.MarketMatch
                ? market?.Share
                : checks.Where(c => c.Part == part && c.Status != CvCheckStatus.Note).ToList() is { Count: > 0 } graded
                    ? (double)graded.Count(c => c.Status == CvCheckStatus.Pass) / graded.Count
                    : null;
            var score = fraction is { } f ? (int)Math.Round(f * 100, MidpointRounding.AwayFromZero) : (int?)null;
            return new CvPartGrade(part, Weights[part], score, score is { } s ? LetterFor(s) : null);
        }).ToList();
        var graded = parts.Where(p => p.Score is not null).ToList();
        var overall = graded.Count == 0 ? 0
            : (int)Math.Round((double)graded.Sum(p => p.Weight * p.Score!.Value) / graded.Sum(p => p.Weight), MidpointRounding.AwayFromZero);
        return new CvGrade(overall, LetterFor(overall), parts, TopFixes(checks));
    }

    public static char LetterFor(int score) => Letters.FirstOrDefault(l => score >= l.From) is { Letter: not '\0' } l ? l.Letter : 'E';

    /// <summary>
    /// The fixes worth the most points: a check's worth is its part's weight shared among that part's graded checks.
    /// The market match counts as one check worth its whole part.
    /// </summary>
    private static IReadOnlyList<CvCheck> TopFixes(IReadOnlyList<CvCheck> checks)
    {
        var gradedPerPart = checks.Where(c => c.Status != CvCheckStatus.Note).GroupBy(c => c.Part).ToDictionary(g => g.Key, g => g.Count());
        return checks.Where(c => c.Status == CvCheckStatus.Fix)
            .Select((c, i) => (Check: c, Worth: (double)Weights[c.Part] / gradedPerPart[c.Part], Order: i))
            .OrderByDescending(x => x.Worth).ThenBy(x => x.Order)
            .Take(TopFixCount).Select(x => x.Check).ToList();
    }
}
