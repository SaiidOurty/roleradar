namespace RoleRadar.Core;

/// <summary>A search split into what to look for and a town typed after it: "c# developer peterborough".</summary>
public sealed record TownSearch(string Search, string Town);

/// <summary>
/// The search box only searches titles (round 4, PR 18), so "c# developer peterborough" finds nothing and falls back to
/// loose matches. When the last word or two name a place Role Radar knows, the page offers the split; it never switches
/// on its own, since a town name can be a word too ("Reading", "Bath").
/// </summary>
public static class TownInSearch
{
    /// <summary>
    /// The split, trying the last two words before the last one ("milton keynes"), as the visitor typed them; null when
    /// neither is a known place, nothing would be left to search for, or the place is a whole region ("London" is a city,
    /// "Scotland" is too broad to be near).
    /// </summary>
    public static TownSearch? Suggest(string? search, Func<string, GeoPoint?> pointOf)
    {
        var words = (search ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var take in new[] { 2, 1 })
        {
            if (words.Length <= take) continue;
            var town = string.Join(' ', words[^take..]);
            if (UkPlace.IsBroadArea(town) || pointOf(town) is null) continue;
            return new(string.Join(' ', words[..^take]), Capitalised(town));
        }
        return null;
    }

    private static string Capitalised(string town) =>
        string.Join(' ', town.Split(' ').Select(w => w.Length == 0 ? w : char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant()));
}
