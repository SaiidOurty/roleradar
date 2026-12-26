namespace RoleRadar.Core;

/// <summary>Why a tracked role is close to a pasted advert, strongest first (round 3, PR 10).</summary>
public enum LikenessKind { SameAdvertiserAndTitle, SimilarText, SimilarTitleSameArea, SimilarTitle }

/// <summary>A tracked role close to a pasted advert, with how close (0 to 1) and why.</summary>
public sealed record AdvertLikeness(RoleView Role, double Similarity, LikenessKind Kind)
{
    /// <summary>Title words in common, as a share of both titles' words, for a "similar title".</summary>
    public const double TitleThreshold = 0.3;

    /// <summary>Shared three-word runs with one of the role's adverts, for "similar text": wording, not just a topic.</summary>
    public const double TextThreshold = 0.2;

    /// <summary>Title words in common for "same advertiser and title", with the advertiser named in the paste.</summary>
    public const double SameTitleThreshold = 0.5;

    /// <summary>
    /// How a role compares with a pasted advert, or null when nothing passes the low thresholds above. The place and the
    /// advertiser count only when the paste names them: one of the role's places, or one of its advertisers, as whole
    /// words. A junior .NET advert in Peterborough finds the Peterborough .NET roles as "similar title in the same area".
    /// </summary>
    /// <param name="pasted">The paste's title and text through <see cref="Text.Canonicalise"/>, padded with a space each side.</param>
    public static AdvertLikeness? Of(RoleView role, IReadOnlySet<string> titleTokens, IReadOnlySet<string> shingles,
        IReadOnlySet<string>[] roleShingles, string pasted)
    {
        var title = titleTokens.Count == 0 ? 0 : Text.Jaccard(titleTokens, role.Cluster.TitleTokens);
        var text = shingles.Count == 0 || roleShingles.Length == 0 ? 0 : roleShingles.Max(f => Text.Jaccard(shingles, f));
        var sameArea = role.Cluster.Locations.Any(place => Names(pasted, place));
        var sameAdvertiser = role.Cluster.Posters.Any(poster => Names(pasted, Text.PosterKey(poster)));

        if (sameAdvertiser && title >= SameTitleThreshold) return new(role, Math.Max(text, (1 + title) / 2), LikenessKind.SameAdvertiserAndTitle);
        if (text >= TextThreshold) return new(role, text, LikenessKind.SimilarText);
        if (title >= TitleThreshold) return sameArea
            ? new(role, title * 0.9, LikenessKind.SimilarTitleSameArea)
            : new(role, title * 0.6, LikenessKind.SimilarTitle);
        return null;
    }

    /// <summary>Whether the paste has the name as whole words; a name of one or two letters never counts.</summary>
    private static bool Names(string pasted, string name)
    {
        var key = Text.Canonicalise(name);
        return key.Length > 2 && pasted.Contains($" {key} ", StringComparison.Ordinal);
    }
}
