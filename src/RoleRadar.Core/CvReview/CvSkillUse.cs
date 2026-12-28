namespace RoleRadar.Core;

/// <summary>Where a CV shows a skill (round 3, CV4), best first: inside the latest job's bullets counts most.</summary>
/// <remarks><see cref="Learning"/> (round 4, PR 03): named only where the CV says it lacks the skill or is learning it; worth nothing, and not suggested.</remarks>
public enum CvSkillUse { LatestJob, EarlierJob, Listed, Learning, Missing }
