using System.Globalization;
using RoleRadar.Core;

namespace RoleRadar.Web.Components.Shared;

public static class UiFormat
{
    private static readonly CultureInfo Gb = CultureInfo.GetCultureInfo("en-GB");

    public static string Money(decimal value) =>
        value >= 1000 ? $"£{Math.Round(value / 1000m, value % 1000 == 0 ? 0 : 1).ToString(Gb)}k" : $"£{value:N0}";

    public static string Salary(RoleView r) => r.Cluster.DisclosedSalary is { } d
        ? d.Min == d.Max ? Money(d.Min) : $"{Money(d.Min)}–{Money(d.Max)}"
        : r.EstimatedSalary is { } e ? $"~{Money(e.P25)}–{Money(e.P75)}" : "Not stated";

    public static string Ago(DateTimeOffset when, DateTimeOffset now)
    {
        var days = (int)Math.Floor((now - when).TotalDays);
        return days switch { <= 0 => "today", 1 => "yesterday", < 60 => $"{days} days ago", _ => $"{days / 30} months ago" };
    }

    public static string VerdictLabel(Verdict v) => v switch
    {
        Verdict.LikelyReal => "Likely real",
        Verdict.MixedSignals => "Mixed signals",
        _ => "Treat with caution",
    };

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

    public static string Percent(double share) => $"{Math.Round(share * 100):0}%";

    /// <summary>"Leeds" or "Leeds +2" when the same role is listed under several towns.</summary>
    public static string Places(RoleCluster c) =>
        c.Locations.Count switch { 0 => "Location not stated", 1 => c.Locations[0], var n => $"{c.Locations[0]} +{n - 1}" };

    public static string Poster(PosterType p) => p switch
    {
        PosterType.Agency => "Agency",
        PosterType.DirectEmployer => "Direct employer",
        _ => "Unknown",
    };
}
