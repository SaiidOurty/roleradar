using System.Text;

namespace RoleRadar.Core;

/// <summary>
/// The CV report as Markdown (round 3, CV5), for the person to download: grades, the top fixes, every check with its
/// reason and source, and the market match. It holds what was found, never the CV's text.
/// </summary>
public static class CvReport
{
    public static string Markdown(CvGrade grade, IReadOnlyList<CvCheck> checks, CvMarketMatch? market, string? target, DateOnly on, string siteUrl, int words = 0)
    {
        var md = new StringBuilder();
        md.AppendLine(grade.Graded ? $"# CV check: {grade.Letter} ({grade.Score} out of 100)" : "# CV check: not graded").AppendLine();
        md.AppendLine($"Checked on {on:d MMMM yyyy} at {siteUrl}/cv{(target is null ? "" : $", aiming for {target}")}.").AppendLine();
        if (grade.Limit != CvGradeLimit.None) md.AppendLine(CvSense.Explain(grade.Limit, words)).AppendLine();
        md.AppendLine("| Part | Weight | Grade |").AppendLine("|---|---|---|");
        foreach (var p in grade.Parts)
            md.AppendLine($"| {Name(p.Part)} | {p.Weight} | {(p.Score is { } s ? $"{p.Letter} ({s})" : "not graded")} |");
        md.AppendLine();
        if (grade.TopFixes.Count > 0)
        {
            md.AppendLine("## Top fixes").AppendLine();
            foreach (var (fix, i) in grade.TopFixes.Select((f, i) => (f, i))) md.AppendLine($"{i + 1}. **{fix.Title}.** {fix.Found}");
            md.AppendLine();
        }
        if (market is not null)
        {
            md.AppendLine("## Skills the market asks for").AppendLine();
            md.AppendLine($"From {market.Benchmark.RolesNamingSkills:N0} live roles whose adverts name a skill (of {market.Benchmark.RolesRead:N0} read for skills), each skill counted by how often it's asked for, {market.Benchmark.AsOf:d MMMM yyyy}.").AppendLine();
            foreach (var s in market.Skills) md.AppendLine($"- {s.Skill.Skill} ({s.Skill.Roles:N0} roles): {Use(s.Use)}");
            md.AppendLine();
        }
        md.AppendLine("## Every check").AppendLine();
        foreach (var part in checks.GroupBy(c => c.Part).OrderBy(g => g.Key))
        {
            md.AppendLine($"### {Name(part.Key)}").AppendLine();
            foreach (var c in part)
                md.AppendLine($"- **{Status(c.Status)} {c.Title}.** {c.Found} {c.Why} Source: [{c.Source.Name}]({c.Source.Url})");
            md.AppendLine();
        }
        return md.ToString();
    }

    public static string Name(CvPart part) => part switch
    {
        CvPart.Readable => "Readable",
        CvPart.MarketMatch => "Market match",
        CvPart.Evidence => "Evidence",
        _ => "UK conventions",
    };

    private static string Status(CvCheckStatus status) => status switch { CvCheckStatus.Pass => "Pass:", CvCheckStatus.Fix => "Fix:", _ => "Note:" };

    private static string Use(CvSkillUse use) => use switch
    {
        CvSkillUse.LatestJob => "shown in your latest job",
        CvSkillUse.EarlierJob => "shown in an earlier job",
        CvSkillUse.Listed => "only listed",
        CvSkillUse.Learning => "you say you're learning this",
        _ => "not in your CV (if you've used it, say where)",
    };
}
