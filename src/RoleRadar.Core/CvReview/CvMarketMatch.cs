namespace RoleRadar.Core;

/// <summary>A CV against a benchmark (round 3, CV4): each top skill and where it shows, the share earned (0 to 1), and the check.</summary>
public sealed record CvMarketMatch(CvBenchmark Benchmark, IReadOnlyList<CvSkillMatch> Skills, double Share, CvCheck Check)
{
    /// <summary>The skills the CV doesn't mention: "if you've used these, say where".</summary>
    public IEnumerable<CvBenchmarkSkill> Missing => Skills.Where(s => s.Use == CvSkillUse.Missing).Select(s => s.Skill);

    /// <summary>The skills only listed, not shown in a job: worth a bullet that shows them in use.</summary>
    public IEnumerable<CvBenchmarkSkill> ListedOnly => Skills.Where(s => s.Use == CvSkillUse.Listed).Select(s => s.Skill);
}
