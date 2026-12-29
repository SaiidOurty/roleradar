using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Infrastructure.Places;
using RoleRadar.Web.Api.Contracts;

namespace RoleRadar.Web;

/// <summary>
/// The public JSON API under /api and the RSS feed. Both are rate limited and cached for 60 seconds.
/// Endpoints only check input, call a service and map the result to a type in <see cref="Api.Contracts"/>: nothing internal
/// (a database entity or an analysis model) is returned as it is, so the API changes only when a contract does.
/// </summary>
public static class ApiEndpoints
{
    public static void MapRoleRadarApi(this WebApplication app)
    {
        var api = app.MapGroup("/api").RequireRateLimiting("api").CacheOutput("api").WithTags("RoleRadar");
        // Every endpoint takes an optional category key (see /api/categories); leave it out for all of UK tech.

        api.MapGet("/categories", () => Categories.All.Select(CategoryDto.From).ToList())
            .WithSummary("The job categories Role Radar tracks, with the job-board searches behind each.");

        api.MapGet("/stats", async (MarketSnapshotService s, string? category, CancellationToken ct) =>
                UnknownCategory(category) ? BadCategory() : Results.Ok(MarketStatsDto.From((await s.GetAsync(ct)).StatsFor(Categories.Find(category)?.Key))))
            .WithSummary("Market numbers, for all of UK tech or one category: adverts, distinct roles, duplicate, agency and hidden-salary shares.");

        api.MapGet("/roles", async (MarketSnapshotService s, VisitorLocationService places, [AsParameters] RoleFilter filter, CancellationToken ct) =>
            {
                var (query, error) = await filter.ParseAsync(places, ct);
                if (error is not null) return error;
                var snapshot = await s.GetAsync(ct);
                var roles = query!.Apply(snapshot.LiveRoles, snapshot.PointOf);
                roles = query.Near is not null ? query.NearestFirst(roles, snapshot.PointOf) : query.PhraseFirst(roles);
                return Results.Ok(roles.Select(r => RoleSummary.From(r, DistanceDto.From(query.DistanceTo(r, snapshot.PointOf), query.Near), RoleSummary.ListLocations)).ToList());
            })
            .WithSummary("Live roles, best signal first, each listing at most 5 of its places (locationCount says how many it has; /api/roles/{id} lists them all). Filter by category, minimum score (0-100), a title search (q), sponsor=true for employers licensed to sponsor Skilled Worker visas, mode=remote|hybrid|office, contract=true|false, ir35=outside|inside, verdict=likelyreal|mixedsignals|treatwithcaution, skills=<the skills you have, separated by |> (roles needing another essential skill are left out, and so are roles whose essential skills aren't known unless unknownSkills=true), hideClearance=1 (no roles needing security clearance or police vetting) and hideUkNationalsOnly=1 (no roles open to sole UK nationals only). " +
                         "near=<town, city or postcode district such as CB2> keeps roles within radius=5|10|25|50|100 miles (default 25) in a straight line, nearest first, each with its distance; remote roles stay unless remote=false, and roles with no precise location are left out unless unlocated=true. A full postcode is refused: send its district.");

        api.MapGet("/roles/{id}", async (MarketSnapshotService s, TimeProvider clock, string id, CancellationToken ct) =>
                (await s.GetAsync(ct)).Find(id) is { } role
                    ? Results.Ok(RoleDetail.From(role, clock.GetUtcNow()))
                    : Results.Problem("No role has this id. GET /api/roles lists the current ones.", statusCode: 404))
            .WithSummary("One role by its id from /api/roles, with every advert behind it: advertiser, location, link, first and last seen, and whether it has closed. Advert text isn't served.");

        api.MapGet("/history", async (MarketHistoryService h, int? days, string? category, CancellationToken ct) =>
                UnknownCategory(category) ? BadCategory() : Results.Ok((await h.GetAsync(days ?? 90, Categories.Find(category)?.Key, ct)).Select(MarketDayDto.From).ToList()))
            .WithSummary("The market day by day (default last 90 days, at most 366), for all of UK tech or one category: live roles, new roles, shares, median pay and skill counts. Backfilled days were rebuilt from stored adverts. medianSalary is null when fewer than 10 roles state a plausible annual salary. salaryRoles/salaryP25/salaryP75 and dayRateRoles/dayRateP25/dayRateMedian/dayRateP75 give annual pay and day rates apart: the counts are null on days recorded before they were measured and on backfilled days (rebuilt from surviving adverts), the figures null below 10 roles.");

        api.MapGet("/cv-benchmark", async (CvBenchmarks benchmarks, VisitorLocationService places, string? category, string? level, string? near, int? radius, CancellationToken ct) =>
            {
                var (seniority, ok) = CvBenchmarks.ParseLevel(level);
                if (!ok) return Results.Problem("Unknown level. Use junior, mid, senior or lead, or leave it out for every level.", statusCode: 400);
                var (query, error) = await new RoleFilter { Category = category, Near = near, Radius = radius }.ParseAsync(places, ct);
                if (error is not null) return error;
                return Results.Ok(CvBenchmarkDto.From(await benchmarks.ForAsync(query!, seniority, ct)));
            })
            .WithSummary("What the market asks for, for checking a CV against: the 10 skills most often called essential in live roles of a category, level=junior|mid|senior|lead and area (near and radius, as /api/roles reads them), with how many roles ask for each and their share of rolesNamingSkills. rolesRead counts the live roles whose adverts have been read for skills, and rolesNamingSkills those whose adverts name at least one; below 30 of those, enough is false and skills is empty. For a stack category, another stack's language (C++ for dotnet) is left out. Never takes CV text.");

        // RSS for any search: a saved search becomes an alert in any feed reader, with no accounts or emails.
        app.MapGet("/feed.xml", async (HttpContext http, MarketSnapshotService s, VisitorLocationService places, TimeProvider clock, IOptions<RoleRadarOptions> options,
                [AsParameters] RoleFilter filter, CancellationToken ct) =>
            {
                var (query, error) = await filter.ParseAsync(places, ct);
                if (error is not null) return error;
                var snapshot = await s.GetAsync(ct);
                var feed = RssFeed.Build(snapshot.LiveRoles, SiteAddress.Root(options.Value, http.Request), query!, clock.GetUtcNow(), snapshot.PointOf);
                return Results.Text(feed.Declaration + Environment.NewLine + feed.ToString(), "application/rss+xml; charset=utf-8");
            })
            .RequireRateLimiting("api").CacheOutput("api").ExcludeFromDescription();
    }

    internal static bool UnknownCategory(string? category) =>
        !string.IsNullOrEmpty(category) && !string.Equals(category, Categories.AllKey, StringComparison.OrdinalIgnoreCase) && Categories.Find(category) is null;

    internal static IResult BadCategory() => Results.Problem("Unknown category. GET /api/categories lists the keys.", statusCode: 400);
}

/// <summary>The role filters /api/roles and /feed.xml share, read from the query string.</summary>
public sealed class RoleFilter
{
    [FromQuery(Name = "minScore")] public int? MinScore { get; init; }
    [FromQuery(Name = "q")] public string? Q { get; init; }
    [FromQuery(Name = "category")] public string? Category { get; init; }
    [FromQuery(Name = "sponsor")] public bool? Sponsor { get; init; }
    [FromQuery(Name = "mode")] public string? Mode { get; init; }
    [FromQuery(Name = "contract")] public bool? Contract { get; init; }
    [FromQuery(Name = "ir35")] public string? Ir35 { get; init; }
    [FromQuery(Name = "verdict")] public string? Verdict { get; init; }
    [FromQuery(Name = "skills")] public string? Skills { get; init; }
    [FromQuery(Name = RoleQueryLink.UnknownSkills)] public bool? UnknownSkills { get; init; }
    [FromQuery(Name = "training")] public bool? Training { get; init; }

    // Round 4, PR 05: without these three, /api/roles and /feed.xml ignored them and sent every role. Kept as text so the
    // link reader decides what's valid (1, true, 0 or false) and names a bad value, as it does for the roles page.
    [FromQuery(Name = RoleQueryLink.HideClearance)] public string? HideClearance { get; init; }
    [FromQuery(Name = RoleQueryLink.HideUkNationalsOnly)] public string? HideUkNationalsOnly { get; init; }
    [FromQuery(Name = RoleQueryLink.OldClearance)] public string? OldClearance { get; init; }
    [FromQuery(Name = "near")] public string? Near { get; init; }
    [FromQuery(Name = "radius")] public int? Radius { get; init; }
    [FromQuery(Name = "remote")] public bool? Remote { get; init; }
    [FromQuery(Name = "unlocated")] public bool? Unlocated { get; init; }

    /// <summary>How long to wait when the place lookup is busy: its allowance is per minute.</summary>
    internal static readonly TimeSpan RetryLookupAfter = TimeSpan.FromMinutes(1);

    /// <summary>
    /// <see cref="Parse"/>, then the <c>near</c> place looked up: a place that can't be settled is a 400 with its message
    /// (and choices, when there are some); a busy or unreachable lookup is a 503 with Retry-After.
    /// </summary>
    public async Task<(RoleQuery? Query, IResult? Error)> ParseAsync(VisitorLocationService places, CancellationToken ct)
    {
        var (query, error) = Parse();
        if (error is not null || string.IsNullOrWhiteSpace(Near)) return (query, error);

        var lookup = await places.ResolveAsync(Near, ct);
        return lookup.Status switch
        {
            VisitorLookupStatus.Found => (query! with { Near = lookup.Location }, null),
            VisitorLookupStatus.Busy or VisitorLookupStatus.Unavailable =>
                (null, new RetryAfterResult(Results.Problem(lookup.Message, statusCode: 503), RetryLookupAfter)),
            _ => (null, Results.Problem(lookup.Message, statusCode: 400,
                extensions: lookup.Choices.Count > 0 ? new Dictionary<string, object?> { ["choices"] = lookup.Choices } : null)),
        };
    }

    /// <summary>
    /// The filters as a <see cref="RoleQuery"/>, or a 400 naming the first bad one (read by <see cref="RoleQueryLink"/>,
    /// like the roles page). Unknown values are refused rather than silently meaning "everything".
    /// </summary>
    public (RoleQuery? Query, IResult? Error) Parse()
    {
        if (ApiEndpoints.UnknownCategory(Category)) return (null, ApiEndpoints.BadCategory());
        var read = RoleQueryLink.Read(Value);
        return read.Problems is [var first, ..] ? (null, Results.Problem(first.Message, statusCode: 400)) : (read.Query, null);
    }

    /// <summary>A bound parameter as the text a link would carry.</summary>
    private string? Value(string name) => name switch
    {
        "category" => Category,
        "q" => Q,
        "minScore" => MinScore?.ToString(CultureInfo.InvariantCulture),
        "sponsor" => Flag(Sponsor),
        "mode" => Mode,
        "contract" => Flag(Contract),
        "ir35" => Ir35,
        "verdict" => Verdict,
        "skills" => Skills,
        RoleQueryLink.UnknownSkills => Flag(UnknownSkills),
        "training" => Flag(Training),
        RoleQueryLink.HideClearance => HideClearance,
        RoleQueryLink.HideUkNationalsOnly => HideUkNationalsOnly,
        RoleQueryLink.OldClearance => OldClearance,
        "near" => Near,
        "radius" => Radius?.ToString(CultureInfo.InvariantCulture),
        "remote" => Flag(Remote),
        "unlocated" => Flag(Unlocated),
        _ => null,
    };

    private static string? Flag(bool? value) => value switch { true => "true", false => "false", null => null };
}
