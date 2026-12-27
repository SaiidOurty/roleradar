using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>
/// Checks an AI rewrite of a CV bullet before it's shown (round 3, CV6): it may only reword what the bullet says. A
/// rewrite with a number the bullet didn't have, or a marker for removed details that wasn't there, is dropped.
/// "[add figure]" is how the rewrite asks the person to fill in a number they know.
/// </summary>
public static partial class CvRewriteGuard
{
    public const string AddFigure = "[add figure]";

    /// <summary>Why the rewrite can't be shown, or null when it only rewords the bullet.</summary>
    public static string? Problem(string before, string after)
    {
        if (string.IsNullOrWhiteSpace(after)) return "The rewrite was empty.";
        var had = Numbers().Matches(before).Select(m => m.Value).ToHashSet();
        if (Numbers().Matches(after).Select(m => m.Value).FirstOrDefault(n => !had.Contains(n)) is { } added)
            return $"It added a number ({added}) your bullet didn't have.";
        var markers = Markers().Matches(before).Select(m => m.Value).ToHashSet();
        if (Markers().Matches(after).Select(m => m.Value).FirstOrDefault(m => m != AddFigure && !markers.Contains(m)) is { } marker)
            return $"It added {marker}, which your bullet didn't have.";
        return null;
    }

    [GeneratedRegex(@"\d+(?:[.,]\d+)?")]
    private static partial Regex Numbers();

    [GeneratedRegex(@"\[[a-z ]+\]")]
    private static partial Regex Markers();
}
