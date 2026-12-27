namespace RoleRadar.Core;

/// <summary>One CV rule as /methodology#cv lists it (round 3, CV7): the check it is, its part, what it looks for, and its source.</summary>
public sealed record CvRule(string Code, CvPart Part, string Title, string Rule, CvSource Source);
