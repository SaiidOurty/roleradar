namespace RoleRadar.Core;

/// <summary>
/// Adverts read straight from an employer's own job board on its applicant tracking system (round 4, PR 16), rather
/// than found by searching a job board such as Reed.
/// </summary>
public static class EmployerBoards
{
    /// <summary>Whether adverts from this source come from employers' own boards.</summary>
    public static bool IsEmployerBoard(this JobSource source) => source is JobSource.Greenhouse;

    /// <summary>
    /// Whether a role counts in the day-by-day history: it has an advert from a job board, not only from employers' own
    /// boards, which would otherwise show up as growth on the day they were switched on (round 4, PR 16).
    /// </summary>
    public static bool CountsInHistory(RoleCluster cluster) => cluster.Listings.Any(l => !l.Source.IsEmployerBoard());

    /// <summary>How the role page names the source of an employer's own advert.</summary>
    public static string Describe(JobSource source) => source switch
    {
        JobSource.Greenhouse => "the employer's own job board (on Greenhouse)",
        _ => source.ToString(),
    };

    /// <summary>
    /// How long a board that can't be read keeps its adverts open before they count as closed: a board that is down for
    /// an hour shouldn't close every role, and one gone for good shouldn't keep them open for the whole live window.
    /// </summary>
    public static readonly TimeSpan KeepWhenUnread = TimeSpan.FromDays(1);

    /// <summary>
    /// Brings one board's stored adverts in line with a read of it. After a read that worked, an advert the board no longer
    /// lists is closed (the employer took it down) and one it lists again is reopened. After a failed read nothing changes
    /// until an advert has gone unseen for <see cref="KeepWhenUnread"/>; then it is closed. Returns how many it closed.
    /// </summary>
    /// <param name="stored">The board's stored adverts.</param>
    /// <param name="listed">External ids the read listed; null when the read failed.</param>
    public static int Reconcile(IEnumerable<JobListing> stored, IReadOnlySet<string>? listed, DateTimeOffset now)
    {
        var closed = 0;
        foreach (var listing in stored)
        {
            var stillListed = listed is null ? now - listing.LastSeenAt < KeepWhenUnread : listed.Contains(listing.ExternalId);
            if (stillListed && listed is not null) listing.ClosedAt = null;
            else if (!stillListed && listing.ClosedAt is null)
            {
                listing.ClosedAt = now;
                closed++;
            }
        }
        return closed;
    }
}

/// <summary>
/// The UK place in an employer board's location (round 4, PR 16). Boards are worldwide, so a posting counts only when its
/// location clearly says the UK: a UK nation word ("London, United Kingdom", "Remote (UK)") or a UK place on its own
/// ("Manchester"). Anything else written beside a town makes it unknown, and unknown is left out: "Cambridge, MA",
/// "London, Ontario" and "Home based - EMEA" are not UK roles.
/// </summary>
public static class EmployerBoardPlace
{
    private static readonly HashSet<string> UkWords = new(StringComparer.OrdinalIgnoreCase)
        { "uk", "u.k.", "united kingdom", "great britain", "gb", "britain", "england", "scotland", "wales", "northern ireland" };

    private static readonly string[] Qualifiers = ["office based", "home based", "hybrid", "remote", "in office", "onsite", "on-site"];

    /// <summary>
    /// The first UK option in the location, as the place to store ("London", or "United Kingdom" when only the country is
    /// named); null when no option is clearly in the UK.
    /// </summary>
    /// <param name="isUkPlace">Whether a name is a known UK place (a council district or a located place).</param>
    public static string? UkPart(string? location, Func<string, bool> isUkPlace)
    {
        if (string.IsNullOrWhiteSpace(location)) return null;
        foreach (var option in Options(location))
        {
            var parts = option.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(Unqualified).Where(p => p.Length > 0).ToList();
            if (parts.Count == 0) continue;
            var places = parts.Where(p => !UkWords.Contains(p)).ToList();
            var saysUk = places.Count < parts.Count;
            // With a UK word, a town not on the lists is still taken ("Erith, United Kingdom"); without one, every part must be a known UK place.
            if (saysUk ? places.All(p => !IsForeignMarker(p)) : places.All(isUkPlace))
                return places.FirstOrDefault(isUkPlace) ?? places.FirstOrDefault() ?? "United Kingdom";
        }
        return null;
    }

    /// <summary>The alternatives a location lists: "London; Remote (UK)", "Cardiff, London or Remote (UK)", "Dublin/London".</summary>
    private static IEnumerable<string> Options(string location) =>
        System.Text.RegularExpressions.Regex.Split(location, @"\s*(?:;|\||/|\bor\b)\s*", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
            .Select(o => o.Trim()).Where(o => o.Length > 0);

    /// <summary>A part without its "Remote", "Office Based -" or "(UK)" wrapping: "Remote (UK)" is "UK", "Office Based - London" is "London".</summary>
    private static string Unqualified(string part)
    {
        var text = part.Trim();
        if (System.Text.RegularExpressions.Regex.Match(text, @"\((?<inner>[^()]+)\)\s*$") is { Success: true } m && UkWords.Contains(m.Groups["inner"].Value.Trim()))
            return m.Groups["inner"].Value.Trim();
        foreach (var q in Qualifiers)
            if (text.StartsWith(q, StringComparison.OrdinalIgnoreCase))
                text = text[q.Length..].TrimStart(' ', '-', '\u2013', ':').Trim();
        if (text.EndsWith(" remote", StringComparison.OrdinalIgnoreCase)) text = text[..^7].Trim();
        return text;
    }

    /// <summary>A short capitalised code beside a town, such as a US state or abroad country ("MA", "NY", "USA"): never read as the UK.</summary>
    private static bool IsForeignMarker(string part) => part.Length is >= 2 and <= 3 && part.All(char.IsAsciiLetterUpper);
}
