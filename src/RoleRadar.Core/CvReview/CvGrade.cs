namespace RoleRadar.Core;

/// <summary>
/// A CV's grades (round 3, CV5): overall (A to E, and out of 100) over the parts that could be graded, each part's grade,
/// and the three fixes worth the most.
/// </summary>
public sealed record CvGrade(int Score, char Letter, IReadOnlyList<CvPartGrade> Parts, IReadOnlyList<CvCheck> TopFixes);
