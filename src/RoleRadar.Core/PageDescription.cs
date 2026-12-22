using System.Globalization;

namespace RoleRadar.Core;

/// <summary>
/// The meta description search results show under a page's title (#126): 110 to 160 characters, so it is neither thin
/// nor cut off. Fixed pages write their own (Web's <c>SitePages</c>); a role page's is built from the role.
/// </summary>
public static class PageDescription
{
    public const int Shortest = 110;
    public const int Longest = 160;

    private const string RoleTopUp = "Pay, signals and every advert for it on Role Radar.";

    /// <summary>"{title} in {place}: {pay}. N adverts from M advertisers merged into one role, signal score S/100."</summary>
    public static string ForRole(RoleView role)
    {
        var c = role.Cluster;
        var text = string.Create(CultureInfo.InvariantCulture,
            $"{c.Title} in {c.Location}: {SalaryFigure.Text(role)}. {Count(c.Listings.Count, "advert")} from {Count(c.Posters.Count, "advertiser")} " +
            $"merged into one role, signal score {role.Signal.Score}/100.");
        return Fit(text, RoleTopUp);
    }

    /// <summary>
    /// The text, with <paramref name="topUp"/> added when it is shorter than <see cref="Shortest"/>, then cut on a word
    /// boundary with an ellipsis when it is longer than <see cref="Longest"/>.
    /// </summary>
    public static string Fit(string text, string topUp = "")
    {
        text = text.Trim();
        if (text.Length < Shortest && topUp.Length > 0) text = $"{text} {topUp.Trim()}";
        if (text.Length <= Longest) return text;
        var space = text.LastIndexOf(' ', Longest - 1);
        var kept = text[..(space > 0 ? space : Longest - 1)].TrimEnd(' ', ',', ';', ':', '.', '·', '–', '-');
        return kept + "…";
    }

    private static string Count(int n, string noun) => n == 1 ? $"1 {noun}" : $"{n} {noun}s";
}
