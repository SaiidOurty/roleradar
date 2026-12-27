namespace RoleRadar.Core;

/// <summary>The four parts a CV is graded on (round 3, CV design), with their weights out of 100.</summary>
public enum CvPart
{
    /// <summary>20: the text comes out cleanly, under standard headings, in one column, with dates in one format.</summary>
    Readable,

    /// <summary>35: the target roles' top essential skills appear, best inside job bullets (CV4).</summary>
    MarketMatch,

    /// <summary>25: bullets start with an action and carry numbers; outcomes over duties (CV3).</summary>
    Evidence,

    /// <summary>20: UK conventions: length, no personal details, LinkedIn, newest first, gaps, clichés.</summary>
    UkConventions,
}
