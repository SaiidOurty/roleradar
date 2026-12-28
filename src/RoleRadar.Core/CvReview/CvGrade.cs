namespace RoleRadar.Core;

/// <summary>
/// A CV's grades (round 3, CV5): overall (A to E, and out of 100) over the parts that could be graded, each part's grade,
/// and the three fixes worth the most. <paramref name="Limit"/> says when the grade was capped or not given (round 4, PR 03).
/// </summary>
public sealed record CvGrade(int Score, char Letter, IReadOnlyList<CvPartGrade> Parts, IReadOnlyList<CvCheck> TopFixes,
    CvGradeLimit Limit = CvGradeLimit.None)
{
    /// <summary>False when the text didn't read as a CV: there is no grade to show.</summary>
    public bool Graded => Limit != CvGradeLimit.NotACv;
}
