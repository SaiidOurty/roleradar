namespace RoleRadar.Core;

/// <summary>Where a CV shows a skill (round 3, CV4), best first: inside the latest job's bullets counts most.</summary>
public enum CvSkillUse { LatestJob, EarlierJob, Listed, Missing }
