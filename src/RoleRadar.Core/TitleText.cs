using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>
/// The page title search results show (#134): at most {Longest} characters so Google doesn't cut it, the brand last and
/// dropped when it doesn't fit. Fixed pages write theirs in Web's <c>SitePages</c> within {Shortest}–{Longest}.
/// </summary>
public static partial class TitleText
{
    public const int Shortest = 25;
    public const int Longest = 60;
    public const string Brand = " · Role Radar";

    /// <summary>"{text} · Role Radar"; just the text when the brand would push it past the limit, cut on a word boundary if still too long.</summary>
    public static string WithBrand(string text)
    {
        text = text.Trim();
        if (text.Length + Brand.Length <= Longest) return text + Brand;
        if (text.Length <= Longest) return text;
        var space = text.LastIndexOf(' ', Longest - 2);
        return text[..(space > 0 ? space : Longest - 1)].TrimEnd(' ', ',', ';', ':', '.', '·', '|', '–', '-') + "…";
    }

    /// <summary>"{title}, {place} · Role Radar": the place tells same-named roles apart. Advert reference codes are left out.</summary>
    public static string ForRole(RoleView role)
    {
        var title = Reference().Replace(role.Cluster.Title, "").Trim();
        var place = role.Cluster.Location.Trim();
        return WithBrand(place.Length == 0 ? title : $"{title}, {place}");
    }

    /// <summary>A trailing advert reference: "(Ref: 7501)", "- REF 1234", "(Job Ref: AB-12)". The code needs a digit, so words such as "Referee" stay.</summary>
    [GeneratedRegex(@"\s*[-–|]?\s*[(\[]?\s*\b(job\s*)?ref(erence)?\b\.?\s*(no\.?|number)?\s*[:#]?\s*(?=[\w/-]*\d)[A-Z0-9][\w/-]*\s*[)\]]?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex Reference();
}
