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

    public static string Salary(RoleView r) => r.Cluster.DisclosedSalary is { } d
        ? d.Min == d.Max ? Money(d.Min) : $"{Money(d.Min)}–{Money(d.Max)}"
        : r.EstimatedSalary is { } e ? $"~{Money(e.P25)}–{Money(e.P75)}" : "Not stated";

    /// <summary>The salary, marked "(estimated)" when no advert states one and it was worked out from similar roles.</summary>
    public static string SalaryWithBasis(RoleView r) =>
        r.Cluster.DisclosedSalary is null && r.EstimatedSalary is not null ? $"{Salary(r)} (estimated)" : Salary(r);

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

    /// <summary>"Leeds" or "Leeds +2" when the same role is listed under several towns.</summary>
    public static string Places(RoleCluster c) =>
        c.Locations.Count switch { 0 => "Location not stated", 1 => c.Locations[0], var n => $"{c.Locations[0]} +{n - 1}" };

    /// <summary>
    /// Where a role is, once the visitor has given a place: "about 12 miles · Cambridge" (to its nearest located place),
    /// "Remote", or its places with "location not precise" when none of them has a location.
    /// </summary>
    public static string PlacesFrom(RoleView role, RoleDistance? distance) =>
        RoleQuery.IsRemote(role) ? "Remote"
        : distance is not null ? $"{distance.Text} · {distance.Place}"
        : $"{Places(role.Cluster)} · location not precise";

    public static string Poster(PosterType p) => p switch
    {
        PosterType.Agency => "Agency",
        PosterType.DirectEmployer => "Direct employer",
        _ => "Unknown",
    };
}
