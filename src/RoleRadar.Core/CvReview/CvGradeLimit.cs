namespace RoleRadar.Core;

/// <summary>
/// Why a CV's grade is held back (round 4, PR 03): not at all, capped because it's very short, not given because the text
/// doesn't read as a CV, or capped at a D because it's written for a different kind of job (round 4, PR 11).
/// </summary>
public enum CvGradeLimit { None, TooShort, NotACv, DifferentJob }
