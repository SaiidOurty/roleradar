namespace RoleRadar.Core;

/// <summary>One of the skills most often called essential for a target: how many roles ask for it, and what share of the roles read.</summary>
public sealed record CvBenchmarkSkill(string Skill, int Roles, double Share);
