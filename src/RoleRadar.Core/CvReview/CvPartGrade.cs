namespace RoleRadar.Core;

/// <summary>One part's grade: its weight, and its score out of 100 with a letter; both null when nothing in it could be graded.</summary>
public sealed record CvPartGrade(CvPart Part, int Weight, int? Score, char? Letter);
