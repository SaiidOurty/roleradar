namespace RoleRadar.Core;

/// <summary>
/// One CV check's result (round 3, CV2): the part it counts towards, how the CV did, a short title, what was found in
/// this CV, why it matters, and where the rule comes from.
/// </summary>
public sealed record CvCheck(string Code, CvPart Part, CvCheckStatus Status, string Title, string Found, string Why, CvSource Source);
