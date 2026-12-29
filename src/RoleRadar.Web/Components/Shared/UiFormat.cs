using System.Globalization;
using RoleRadar.Core;

namespace RoleRadar.Web.Components.Shared;

public static class UiFormat
{
    private static readonly CultureInfo Gb = CultureInfo.GetCultureInfo("en-GB");

    public static string Money(decimal value) =>
        value >= 1000 ? $"£{Math.Round(value / 1000m, 1).ToString("0.#", Gb)}k" : $"£{value:N0}";

    /// <summary>
    /// A pay difference with its sign, always in thousands to the nearest £100 so a column of them reads alike:
    /// "+£6k", "−£2.4k", "+£0.8k", or "±£0" when it rounds to nothing.
    /// </summary>
    public static string MoneyDiff(decimal value)
    {
        var hundreds = Math.Round(Math.Abs(value) / 100m, MidpointRounding.AwayFromZero);
        if (hundreds == 0) return "±£0";
        return (value > 0 ? "+" : "−") + $"£{(hundreds / 10m).ToString("0.#", Gb)}k";
    }

    /// <summary>
    /// The stated pay, with its period when the adverts state one ("£400–£450/day"); an estimate (always annual, from
    /// similar roles' salaries) or "Not stated" otherwise.
    /// </summary>
    /// <summary>In place of a pay figure drawn from too few roles (<see cref="Pay.MinimumSample"/>): "Not enough data (4 roles)".</summary>
    public static string NotEnoughData(int roles) => $"Not enough data ({Count(roles, "role")})";

    /// <summary>The chip for a role paying above market (<see cref="AboveMarket"/>); its full wording is the chip's title.</summary>
    public const string AboveMarketChip = "Above market";

    private static string Range(SalaryFigure f) => f.Min == f.Max ? Money(f.Min) : $"{Money(f.Min)}–{Money(f.Max)}";

    /// <summary>
    /// The pay figure with what it's per and where it comes from (<see cref="SalaryFigure"/>): "£50k–£60k/year",
    /// "£450–£550/day (inferred)" when the adverts don't say what it's per, "~£43k–£61k (estimated)" when none states pay.
    /// </summary>
    public static string SalaryWithBasis(RoleView r) => SalaryFigure.Of(r) switch
    {
        null => "Not stated",
        { Basis: PayBasis.Estimated } e => $"~{Range(e)}{e.Label}",
        var p => $"{Range(p)}{SalaryFigure.Per(p.Period)}{p.Label}",
    };

    /// <summary>
    /// How long ago, in calendar days in UK time: an advert seen yesterday evening is "yesterday" this morning,
    /// not "today" because fewer than 24 hours have passed.
    /// </summary>
    public static string Ago(DateTimeOffset when, DateTimeOffset now)
    {
        var days = UkDate(now).DayNumber - UkDate(when).DayNumber;
        return days switch
        {
            <= 0 => "today",
            1 => "yesterday",
            < 14 => $"{days} days ago",
            < 60 => $"{days / 7} weeks ago",
            _ => $"{days / 30} months ago",
        };
    }

    /// <summary>A length of time to the minute: "45 min", "2 h 10 min", "3 d 4 h". Negative times read "0 min".</summary>
    public static string Elapsed(TimeSpan span) => span switch
    {
        { TotalHours: < 1 } => $"{Math.Max(0, (int)span.TotalMinutes)} min",
        { TotalDays: < 1 } => $"{(int)span.TotalHours} h {span.Minutes} min",
        _ => $"{(int)span.TotalDays} d {span.Hours} h",
    };

    private static readonly TimeZoneInfo Uk = FindUk();

    private static TimeZoneInfo FindUk()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Europe/London"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.Utc; }   // no tz database: UTC is at most an hour out
    }

    /// <summary>The calendar day in the UK at that moment.</summary>
    public static DateOnly UkDate(DateTimeOffset at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, Uk).DateTime);

    public static string VerdictClass(Verdict v) => v switch
    {
        Verdict.LikelyReal => "good",
        Verdict.MixedSignals => "mixed",
        _ => "bad",
    };

    public static string SeverityClass(FlagSeverity s) => s switch
    {
        FlagSeverity.Positive => "pos",
        FlagSeverity.Info => "info",
        FlagSeverity.Warning => "warn",
        _ => "high",
    };

    /// <summary>A bar's CSS width as a share of the longest bar, e.g. "62.5%".</summary>
    public static string BarWidth(double value, double max) =>
        max <= 0 ? "0%" : $"{Math.Round(value / max * 100, 1).ToString(System.Globalization.CultureInfo.InvariantCulture)}%";

    /// <summary>A score change with its sign: "+10", "−15", or "0" for information that doesn't change the score.</summary>
    public static string Points(int points) => points switch { > 0 => $"+{points}", < 0 => $"−{-points}", _ => "0" };

    public static string Percent(double share) => $"{Math.Round(share * 100):0}%";

    /// <summary>The word for a count: "role" for one, "roles" otherwise (or the given plural, e.g. "has"/"have").</summary>
    public static string Plural(int count, string one, string? many = null) => count == 1 ? one : many ?? one + "s";

    /// <summary>A count with its word: "1 role", "3 roles".</summary>
    public static string Count(int count, string one, string? many = null) => $"{count} {Plural(count, one, many)}";

    /// <summary>A fetch's result for the status page: "OK", "Partial: 3 of 48 searches failed" or "Failed", and any retries.</summary>
    public static string RunResult(RoleRadar.Infrastructure.Data.IngestionRun run) =>
        (run.Outcome switch
        {
            RoleRadar.Infrastructure.Data.IngestionOutcome.Partial => $"Partial: {run.SearchesFailed} of {run.SearchesSucceeded + run.SearchesFailed} searches failed",
            RoleRadar.Infrastructure.Data.IngestionOutcome.Failed => "Failed",
            _ => "OK",
        }) + (run.Retries > 0 ? $", {Count(run.Retries, "retry", "retries")}" : "");

    /// <summary>Where a remote role is (#164): the advertised city is usually the agency's, not where you'd work.</summary>
    public const string RemoteUk = RoleLocation.RemoteUk;

    /// <summary>How many advertised cities <see cref="AdvertisedUnder"/> names before "+N".</summary>
    private const int CitiesNamed = 4;

    /// <summary>
    /// "Remote (UK)" for a remote role; otherwise "Leeds" or "Leeds +2" when the same role is listed under several towns,
    /// and "Advertised in 12 places" when one advertiser lists it in many (<see cref="PlaceSpread"/>), counting places as
    /// the score does.
    /// </summary>
    /// <summary>A tracked role's chip on the list: "Interested", "Applied 3 days ago", "Interview", "Offer" or "Rejected".</summary>
    public static string StageChip(AppliedRole applied, DateTimeOffset now) => Applications.StatusOf(applied) switch
    {
        ApplicationStatus.Applied => $"Applied {Ago(applied.AppliedAt, now)}",
        var stage => stage.ToString(),
    };

    /// <summary>A match chip's tooltip: what the figure is, then each part's reason.</summary>
    /// <summary>The names containing what was typed in a filter box, any case; an empty filter keeps them all.</summary>
    public static IReadOnlyList<string> Filtered(IEnumerable<string> names, string? filter) =>
        names.Where(n => string.IsNullOrWhiteSpace(filter) || n.Contains(filter.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>".NET 31% · Cloud & DevOps 28%": each area's share of live roles (round 3, PR 05).</summary>
    public static string SkillAreaTotals(IEnumerable<SkillCount> areas) =>
        string.Join(" · ", areas.Select(a => $"{a.Skill} {Percent(a.Share)}"));

    public static string MatchTitle(RoleMatch match) =>
        (match.MissesMustHave ? MustHavesMissed(match) + ". " : "")
        + "How well it suits what you're looking for (not the signal score): " + string.Join("; ", match.Reasons.Select(r => r.Text)) + ".";

    /// <summary>"Doesn't meet your must-haves: distance, pay" (round 3, PR 04).</summary>
    public static string MustHavesMissed(RoleMatch match) =>
        "Doesn't meet your must-haves: " + string.Join(", ", (match.MustHavesMissed ?? []).Select(p => p switch
        {
            MatchPart.WorkPattern => "working pattern",
            _ => p.ToString().ToLowerInvariant(),
        }));

    public static string Places(RoleView role) =>
        RoleQuery.IsRemote(role) ? RemoteUk
        : role.Spread is { } spread ? $"Advertised in {spread.Places} places"
        : role.Cluster.Locations switch { [] => "Location not stated", [var only] => only, var all => $"{all[0]} +{all.Count - 1}" };

    /// <summary>
    /// The place line on a card: how far the role is once the visitor has given a place, otherwise where it is
    /// ("Remote (UK)" for a remote role, whatever city it was advertised under).
    /// </summary>
    public static string PlaceLine(RoleView role, bool measured, RoleDistance? distance) =>
        RoleQuery.IsRemote(role) || role.Spread is not null || !measured ? Places(role) : PlacesFrom(role, distance);

    /// <summary>
    /// The cities a remote role was advertised under, as secondary detail: "Advertised under Halton, Glasgow"; null when
    /// it isn't remote or names no city.
    /// </summary>
    public static string? AdvertisedUnder(RoleView role) =>
        !RoleQuery.IsRemote(role) || role.Cluster.Locations.Count == 0 ? null
        : "Advertised under " + string.Join(", ", role.Cluster.Locations.Take(CitiesNamed))
          + (role.Cluster.Locations.Count > CitiesNamed ? $" +{role.Cluster.Locations.Count - CitiesNamed}" : "");

    /// <summary>The place line's tooltip: what a distance is measured to, or simply the role's places.</summary>
    public static string PlaceTitle(RoleView role, bool measured, RoleDistance? distance)
    {
        if (RoleQuery.IsRemote(role)) return AdvertisedUnder(role) is { } under ? $"Remote within the UK. {under}" : "Remote within the UK";
        var places = string.Join(", ", role.Cluster.Locations);
        return measured && distance is not null ? $"Straight-line distance to the role's nearest place ({places}), not a commute" : places;
    }

    /// <summary>
    /// "Hybrid, 2 days in office · Contract, outside IR35"; empty when the adverts don't say. "Remote" is left out when the
    /// place line already says it, so a card says it once.
    /// </summary>
    public static string WorkLine(WorkArrangement a, string placeLine)
    {
        var mode = a.Mode == WorkMode.Remote && placeLine.StartsWith("Remote", StringComparison.OrdinalIgnoreCase) ? "" : a.ModeText;
        return string.Join(" · ", new[] { mode, a.ContractText }.Where(s => s.Length > 0));
    }

    /// <summary>
    /// A saved search's default name, from what it finds: "All UK tech roles", or its parts joined
    /// ("“react” · .NET / C# · Remote · Within 10 miles of Leeds"), cut to fit a name.
    /// </summary>
    public static string DescribeSearch(string query)
    {
        var read = RoleQueryLink.ReadQueryString(query);
        var q = read.Query;
        var category = Categories.Find(q.Category)?.Name ?? "UK tech";
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(q.Q)) parts.Add($"“{q.Q.Trim()}”");
        parts.Add(category);
        if (q.Mode is { } mode and not WorkMode.Unknown) parts.Add(new WorkArrangement(mode, null, false, Ir35.Unknown).ModeText);
        parts.Add((q.Contract, q.Ir35) switch
        {
            (false, _) => "Permanent",
            (_, Ir35.Outside) => "Contract, outside IR35",
            (_, Ir35.Inside) => "Contract, inside IR35",
            (true, _) => "Contract",
            _ => "",
        });
        if (q.Verdict is { } verdict) parts.Add(verdict.Label());
        if (q.VisaSponsor) parts.Add("Visa sponsors");
        if (q.Skills is { Count: > 0 } skills) parts.Add($"Skills: {string.Join(", ", skills.Names)}");
        if (!q.IncludeTrainingSchemes) parts.Add("No training schemes");
        if (!q.IncludeClearance) parts.Add("No security clearance");
        if (!q.IncludeUkNationalsOnly) parts.Add("Not sole UK nationals only");
        if (read.Near is { } near)
        {
            parts.Add($"Within {q.RadiusMiles} miles of {near}");
            if (!q.IncludeRemote) parts.Add("Not remote");
            if (q.IncludeUnlocated) parts.Add("With unlocated roles");
        }
        parts.RemoveAll(p => p.Length == 0);
        var name = parts.Count == 1 ? $"All {category} roles" : string.Join(" · ", parts);
        return name.Length <= SavedSearches.MaxNameLength ? name : name[..(SavedSearches.MaxNameLength - 1)].TrimEnd() + "…";
    }

    /// <summary>What importing a list added: "Imported: 2 applications added, 1 updated; 3 saved searches added."</summary>
    public static string Imported(AppliedMerge applications, SavedSearchMerge searches)
    {
        var parts = new List<string>();
        if (applications.Added + applications.Updated > 0) parts.Add($"{Count(applications.Added, "application")} added, {applications.Updated} updated");
        if (searches.Added > 0) parts.Add($"{Count(searches.Added, "saved search", "saved searches")} added");
        return parts.Count == 0 ? "Everything in that file was already saved." : $"Imported: {string.Join("; ", parts)}.";
    }

    /// <summary>The roles page's note when a link had values it couldn't use (they were left out, not an error).</summary>
    public static string LeftOutOfLink(IReadOnlyList<string> parameters) =>
        $"This link had filters the page couldn't use, so they were left out: {string.Join(", ", parameters)}.";

    /// <summary>The button under a long list: "Show the other 47 roles", or "Show 50 more of 120 roles".</summary>
    /// <summary>The fold under a role whose advertiser posted the same job in other places within two weeks (#166, round 3 PR 03).</summary>
    public static string CopiesSummary(ListEntry entry) =>
        $"{entry.Lead.Cluster.Representative.Company} also posted this in {Count(entry.Copies.Count, "more place")}";

    public static string ShowMore(int remaining, int pageSize) => remaining switch
    {
        1 => "Show 1 more role",
        _ when remaining <= pageSize => $"Show the other {remaining} roles",
        _ => $"Show {pageSize} more of {remaining} roles",
    };

    /// <summary>
    /// Where a role is, once the visitor has given a place: "about 12 miles · Cambridge" (to its nearest located place),
    /// "Remote", or its places with "location not precise" when none of them has a location.
    /// </summary>
    public static string PlacesFrom(RoleView role, RoleDistance? distance) =>
        RoleQuery.IsRemote(role) ? RemoteUk
        : distance is not null ? $"{distance.Text} · {distance.Place}"
        : $"{Places(role)} · location not precise";

    /// <summary>Why a tracked role is close to a pasted advert, in words (round 3, PR 10).</summary>
    public static string Likeness(LikenessKind kind) => kind switch
    {
        LikenessKind.SameAdvertiserAndTitle => "Same advertiser and title",
        LikenessKind.SimilarText => "Similar text",
        LikenessKind.SimilarTitleSameArea => "Similar title in the same area",
        _ => "Similar title, elsewhere",
    };

    /// <summary>An advertiser's kind in words (round 3, PR 06).</summary>
    /// <summary>A kind of advertiser as a plural group name, for the pay transparency rows (round 4, PR 12).</summary>
    public static string AdvertiserGroup(AdvertiserKind kind) => kind switch
    {
        AdvertiserKind.DirectEmployer => "Direct employers",
        AdvertiserKind.Agency => "Agencies",
        AdvertiserKind.JobBoard => "Job boards (employer not named)",
        AdvertiserKind.TrainingOrUnclear => "Training providers / unclear employers",
        _ => "Advertisers of unknown type",
    };

    public static string Advertiser(AdvertiserKind kind) => kind switch
    {
        AdvertiserKind.Agency => "Agency",
        AdvertiserKind.DirectEmployer => "Direct employer",
        AdvertiserKind.JobBoard => "Job board (employer not named)",
        AdvertiserKind.TrainingOrUnclear => "Training provider / unclear employer",
        _ => "Unknown",
    };

    /// <summary>The chip's explanation for a high-volume poster.</summary>
    public static string HighVolumeTitle(AdvertiserReport a) =>
        $"{a.Name} posted {a.Adverts} adverts for {Count(a.Roles, "role")}: over {AdvertiserTypes.HighVolumeRatio} adverts per role in {AdvertiserTypes.VolumeWindow.Days} days.";
    /// <summary>A CV warning in plain words, with what to do (round 3, CV1).</summary>
    public static string CvWarningText(CvWarning warning) => warning switch
    {
        CvWarning.Columns => "Text sits side by side on many lines: columns, a sidebar or a table. Many applicant tracking systems read straight across, mixing the two sides, as the text below shows. One column with clear headings reads cleanly.",
        CvWarning.ImageOnly => "There's almost no text in this PDF: it looks like a scan or a picture of a CV, which a parser can't read at all. Save it from Word or Google Docs as a PDF instead.",
        CvWarning.HeaderOrFooter => "The same text appears at the top or bottom of each page: a header or footer. Many parsers skip them, so keep your name and contact details in the main text.",
        CvWarning.NoContactInText => "No email address or phone number was found in the text. If they're in a header, footer, text box or picture, move them into the main text.",
        _ => warning.ToString(),
    };

    /// <summary>A CV part's name and weight (round 3, CV2).</summary>
    public static string CvPartName(CvPart part) => $"{CvReport.Name(part)} ({CvGrading.Weights[part]})";

    /// <summary>Where a CV shows a market skill (round 3, CV4).</summary>
    public static string CvSkillUse(CvSkillUse use) => use switch
    {
        Core.CvSkillUse.LatestJob => "shown in your latest job",
        Core.CvSkillUse.EarlierJob => "shown in an earlier job",
        Core.CvSkillUse.Listed => "only listed: show it in a job bullet",
        Core.CvSkillUse.Learning => "you say you're learning this",
        _ => "not in your CV",
    };

    /// <summary>A CV target in words: ".NET, senior, near Leeds".</summary>
    public static string CvTarget(string category, Seniority? level, string? near) =>
        string.Join(", ", new[] { category, level?.ToString().ToLowerInvariant(), near is null ? null : $"near {near}" }.Where(x => x is not null));

    /// <summary>A check's result in a word, before its title.</summary>
    public static string CvStatus(CvCheckStatus status) => status switch
    {
        CvCheckStatus.Pass => "✓",
        CvCheckStatus.Fix => "Fix:",
        _ => "Note:",
    };

    /// <summary>What a found section is, for the list of sections (round 3, CV1).</summary>
    public static string CvSectionName(CvSectionKind kind) => kind switch
    {
        CvSectionKind.Top => "Top of the CV (name and contact)",
        CvSectionKind.Profile => "Profile",
        CvSectionKind.Experience => "Experience",
        CvSectionKind.Skills => "Skills",
        CvSectionKind.Education => "Education",
        CvSectionKind.Projects => "Projects",
        CvSectionKind.Certifications => "Certifications",
        _ => "Other",
    };

    public static string Poster(PosterType p) => p switch
    {
        PosterType.Agency => "Agency",
        PosterType.DirectEmployer => "Direct employer",
        _ => "Unknown",
    };
}
