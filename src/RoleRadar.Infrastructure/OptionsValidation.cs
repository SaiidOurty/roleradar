using System.Globalization;
using Microsoft.Extensions.Options;
using RoleRadar.Infrastructure.Ai;
using RoleRadar.Infrastructure.Companies;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Infrastructure.Sources;

namespace RoleRadar.Infrastructure;

/// <summary>
/// The limits each setting must be within. They are checked when the app starts, before the database is touched: a wrong
/// value stops the start with a message naming the setting, its value and where to change it, instead of deleting data,
/// hiding every role or hammering an API. Nothing is quietly replaced with a default.
/// Optional settings (API keys, the search location) aren't checked: leaving one empty switches its feature off.
/// </summary>
internal static class OptionsValidation
{
    public static IEnumerable<string?> Problems(RoleRadarOptions o)
    {
        yield return Between("RoleRadar:HistoryDays", o.HistoryDays, 30, 730, "days",
            "Adverts not seen for this many days are deleted, so a small value deletes most stored adverts; every analysis also loads this many days into memory.");
        yield return Between("RoleRadar:LiveWindowDays", o.LiveWindowDays, 1, 14, "days",
            "Roles seen within this window count as still advertised.");
        yield return Between("RoleRadar:IngestEveryHours", o.IngestEveryHours, 0.25, 168, "hours",
            "Each fetch makes around 190 job-board calls, so polling more often than every 15 minutes overloads the board.");
        // Compared only when the live window is valid itself, so one mistake is reported once.
        if (o.LiveWindowDays is >= 1 and <= 14 && o.IngestEveryHours >= o.LiveWindowDays * 24.0)
            yield return Invariant($"RoleRadar:IngestEveryHours is {o.IngestEveryHours} hours, which isn't shorter than RoleRadar:LiveWindowDays ({o.LiveWindowDays} days): every role would stop counting as live before the next fetch. Fetch more often or widen the live window.");
        yield return Between("RoleRadar:ShutdownDrainSeconds", o.ShutdownDrainSeconds, 0, 25, "seconds",
            "Docker gives a stopping container 30 seconds before killing it, and the app still has to shut down after the wait.");
        yield return Between("RoleRadar:VisitorLookupsPerMinute", o.VisitorLookupsPerMinute, 1, 600, "calls",
            "Visitors' place lookups share this many postcodes.io calls a minute; past it they're asked to try again.");
        yield return Between("RoleRadar:VisitorLookupsPerVisitorPerMinute", o.VisitorLookupsPerVisitorPerMinute, 1, 600, "calls",
            "One visitor may make this many of those calls a minute, so a single client can't use up everyone's allowance.");
        if (!string.IsNullOrWhiteSpace(o.PublicUrl) &&
            !(Uri.TryCreate(o.PublicUrl, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps))
            yield return $"RoleRadar:PublicUrl is \"{o.PublicUrl}\", but it must be a full https:// address (or empty). Feed links use it; any other value would fall back to the address a visitor's request claims. {Where("RoleRadar:PublicUrl")}";
    }

    public static IEnumerable<string?> Problems(ReedOptions o)
    {
        yield return Between("Reed:MaxResultsPerQuery", o.MaxResultsPerQuery, 1, 1000, "adverts",
            "Each search pages through up to this many adverts per filter, 100 per call.");
        yield return Between("Reed:MaxDetailsPerRun", o.MaxDetailsPerRun, 0, 1000, "adverts",
            "Each advert read is one call to Reed; 0 switches reading details off.");
        yield return Between("Reed:RefreshDetailsAfterDays", o.RefreshDetailsAfterDays, 1, 90, "days",
            "Live adverts' details are read again after this many days.");
        yield return Between("Reed:UnreadSharePercent", o.UnreadSharePercent, 0, 100, "percent",
            "The share of each run's details reads kept for adverts never read in full.");
        yield return Between("Reed:MaxBackfillPerRun", o.MaxBackfillPerRun, 0, 5000, "adverts",
            "Extra reads per poll while unread live adverts are waiting; 0 switches the backfill off.");
        yield return Between("Reed:DetailsRetryPauseSeconds", o.DetailsRetryPauseSeconds, 0, 120, "seconds",
            "The first wait after a failed details call.");
        yield return Between("Reed:RecheckQuietAfterHours", o.RecheckQuietAfterHours, 1, 24 * 14, "hours",
            "An advert missing from searches this long is checked for closure.");
        yield return Between("Reed:MaxPageChecksPerRun", o.MaxPageChecksPerRun, 0, 5000, "pages",
            "Each check is one HEAD request to an advert's page on reed.co.uk; 0 switches the checks off.");
        yield return Between("Reed:RecheckPagesAfterHours", o.RecheckPagesAfterHours, 1, 24 * 7, "hours",
            "A live advert's page is checked again after this many hours.");
    }

    public static IEnumerable<string?> Problems(AdzunaOptions o)
    {
        yield return Between("Adzuna:MaxPagesPerQuery", o.MaxPagesPerQuery, 1, 20, "pages", "Each page is one call to Adzuna.");
    }

    public static IEnumerable<string?> Problems(CompaniesHouseOptions o)
    {
        yield return Between("CompaniesHouse:MaxChecksPerRun", o.MaxChecksPerRun, 0, 1000, "advertisers",
            "Each check makes one or two calls; 0 switches checks off.");
        yield return Between("CompaniesHouse:RecheckAfterDays", o.RecheckAfterDays, 1, 365, "days",
            "Advertisers are looked up again after this many days.");
        yield return Between("CompaniesHouse:RecheckUnmatchedAfterDays", o.RecheckUnmatchedAfterDays, 1, 365, "days",
            "Advertisers not found on the register are looked up again after this many days.");
    }

    public static IEnumerable<string?> Problems(ClaudeOptions o)
    {
        if (string.IsNullOrWhiteSpace(o.Model))
            yield return $"Claude:Model is empty, but it must name a Claude model, e.g. \"claude-opus-5-5\". {Where("Claude:Model")}";
        yield return Between("Claude:DailyLimit", o.DailyLimit, 0, 1000, "explanations",
            "Each new explanation is a paid call; 0 switches them off.");
        yield return Between("Claude:HourlyLimit", o.HourlyLimit, 0, 1000, "explanations",
            "Each new explanation is a paid call; 0 switches them off.");
        yield return Between("Claude:CvDailyLimit", o.CvDailyLimit, 0, 10000, "CV rewrites",
            "Each CV rewrite is a paid call; 0 switches them off.");
        yield return Between("Claude:CvHourlyLimit", o.CvHourlyLimit, 0, 10000, "CV rewrites",
            "Each CV rewrite is a paid call; 0 switches them off.");
    }

    /// <summary>Null when the value is within the limits (and is a number at all), otherwise the message.</summary>
    private static string? Between(string setting, double value, double min, double max, string unit, string why) =>
        value >= min && value <= max
            ? null
            : Invariant($"{setting} is {value}, but it must be between {min} and {max} {unit}. {why} {Where(setting)}");

    private static string Where(string setting) =>
        $"Change {setting} in appsettings.json or the {setting.Replace(":", "__")} environment variable.";

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    /// <summary>Reports every problem with one options class at once, so a misconfigured deploy is fixed in one go.</summary>
    public sealed class Validator<T>(Func<T, IEnumerable<string?>> problems) : IValidateOptions<T> where T : class
    {
        public ValidateOptionsResult Validate(string? name, T options) =>
            problems(options).OfType<string>().ToList() is { Count: > 0 } found ? ValidateOptionsResult.Fail(found) : ValidateOptionsResult.Success;
    }
}
