namespace RoleRadar.Core;

/// <summary>One benchmark skill and where the CV shows it.</summary>
public sealed record CvSkillMatch(CvBenchmarkSkill Skill, CvSkillUse Use);
