namespace RoleRadar.Core;

/// <summary>Why a CV's grade is held back (round 4, PR 03): not at all, capped because it's very short, or not given because the text doesn't read as a CV.</summary>
public enum CvGradeLimit { None, TooShort, NotACv }
