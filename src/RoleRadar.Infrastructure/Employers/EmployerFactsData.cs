using System.Globalization;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Places;

namespace RoleRadar.Infrastructure.Employers;

/// <summary>
/// Reads the two employer-facts files shipped with the site (round 4, PR 19; Employers/Data, built by
/// tools/employer-facts/build.mjs from the official downloads).
/// </summary>
public static class EmployerFactsData
{
    public static EmployerFacts Load() => Parse(
        Lines(PlaceReferenceData.Resource("gender-pay-gap.csv")), Lines(PlaceReferenceData.Resource("disability-confident.csv")));

    public static EmployerFacts Parse(IReadOnlyList<string> payGapLines, IReadOnlyList<string> disabilityConfidentLines)
    {
        var year = int.Parse(Setting(payGapLines, "year"), CultureInfo.InvariantCulture);
        var listed = DateOnly.ParseExact(Setting(disabilityConfidentLines, "listed") + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var payGaps = Rows(payGapLines).Select(f => new PayGapReport(f[0], f[1], f[2], f[3], Percent(f[4]), Percent(f[5])));
        var dc = Rows(disabilityConfidentLines).Select(f => new DisabilityConfidentEntry(f[0], f[1]));
        return new EmployerFacts(payGaps, year, dc, listed);
    }

    private static string[] Lines(string text) => text.ReplaceLineEndings("\n").Split('\n');

    /// <summary>A "# name,value" note line.</summary>
    private static string Setting(IEnumerable<string> lines, string name) =>
        lines.First(l => l.StartsWith($"# {name},", StringComparison.Ordinal))[(name.Length + 3)..].Trim();

    /// <summary>Data rows: '#' lines are notes, and the first other line is the header.</summary>
    private static IEnumerable<List<string>> Rows(IEnumerable<string> lines) =>
        Csv.Read(lines.Where(l => l.Length > 0 && !l.StartsWith('#'))).Skip(1);

    private static decimal? Percent(string text) =>
        decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : null;
}
