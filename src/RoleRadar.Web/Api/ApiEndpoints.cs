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
                if (query.Near is not null) roles = query.NearestFirst(roles, snapshot.PointOf);
                return Results.Ok(roles.Select(r => RoleSummary.From(r, DistanceDto.From(query.DistanceTo(r, snapshot.PointOf), query.Near))).ToList());
            })
            .WithSummary("Live roles, best signal first. Filter by category, minimum score (0-100), a title search (q), sponsor=true for employers licensed to sponsor Skilled Worker visas, mode=remote|hybrid|office, contract=true|false, ir35=outside|inside and verdict=likelyreal|mixedsignals|treatwithcaution. " +
                         "near=<town, city or postcode district such as CB2> keeps roles within radius=5|10|25|50|100 miles (default 25) in a straight line, nearest first, each with its distance; remote roles stay unless remote=false, and roles with no precise location are left out unless unlocated=true. A full postcode is refused: send its district.");

        api.MapGet("/history", async (MarketHistoryService h, int? days, string? category, CancellationToken ct) =>
                UnknownCategory(category) ? BadCategory() : Results.Ok((await h.GetAsync(days ?? 90, Categories.Find(category)?.Key, ct)).Select(MarketDayDto.From).ToList()))
            .WithSummary("The market day by day (default last 90 days, at most 366), for all of UK tech or one category: live roles, new roles, shares, median pay and skill counts. Backfilled days were rebuilt from stored adverts.");

        // RSS for any search: a saved search becomes an alert in any feed reader, with no accounts or emails.
        app.MapGet("/feed.xml", async (HttpContext http, MarketSnapshotService s, VisitorLocationService places, TimeProvider clock, IOptions<RoleRadarOptions> options,
                [AsParameters] RoleFilter filter, CancellationToken ct) =>
            {
                var (query, error) = await filter.ParseAsync(places, ct);
                if (error is not null) return error;
                var snapshot = await s.GetAsync(ct);
                var feed = RssFeed.Build(snapshot.LiveRoles, SiteRoot(options.Value, http.Request), query!, clock.GetUtcNow(), snapshot.PointOf);
                return Results.Text(feed.Declaration + Environment.NewLine + feed.ToString(), "application/rss+xml; charset=utf-8");
            })
            .RequireRateLimiting("api").CacheOutput("api").ExcludeFromDescription();
    }

    /// <summary>
    /// The site's address for links in the feed: the configured public https address, or failing that the request's own,
    /// which a client controls through the Host header.
    /// </summary>
    internal static Uri SiteRoot(RoleRadarOptions options, HttpRequest request) =>
        Uri.TryCreate(options.PublicUrl?.TrimEnd('/') + "/", UriKind.Absolute, out var configured) && configured.Scheme == Uri.UriSchemeHttps
            ? configured
            : new Uri($"{request.Scheme}://{request.Host}{request.PathBase}/");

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
    /// The filters as a <see cref="RoleQuery"/>, or a 400 naming the bad one.
    /// Unknown values are refused rather than silently meaning "everything".
    /// </summary>
    public (RoleQuery? Query, IResult? Error) Parse()
    {
        if (ApiEndpoints.UnknownCategory(Category)) return (null, ApiEndpoints.BadCategory());

        WorkMode? workMode = null;
        if (!string.IsNullOrWhiteSpace(Mode))
        {
            if (!TryNamedEnum<WorkMode>(Mode, out var m) || m == WorkMode.Unknown)
                return (null, Results.Problem("mode must be remote, hybrid or office.", statusCode: 400));
            workMode = m;
        }

        Core.Ir35? ir35 = Ir35?.ToLowerInvariant() switch { null or "" => null, "outside" => Core.Ir35.Outside, "inside" => Core.Ir35.Inside, _ => Core.Ir35.Unknown };
        if (ir35 == Core.Ir35.Unknown) return (null, Results.Problem("ir35 must be outside or inside.", statusCode: 400));

        Core.Verdict? verdict = null;
        if (!string.IsNullOrWhiteSpace(Verdict))
        {
            if (!TryNamedEnum<Core.Verdict>(Verdict, out var v))
                return (null, Results.Problem("verdict must be likelyreal, mixedsignals or treatwithcaution.", statusCode: 400));
            verdict = v;
        }

        if (!string.IsNullOrWhiteSpace(Near))
        {
            // Only a district goes into links and lookups: a full postcode is refused before anything is looked up.
            if (VisitorPlaceInput.Parse(Near).Input is { WasFullPostcode: true } input)
                return (null, Results.Problem($"near takes a town, city or postcode district: send {input.District}, not a full postcode.", statusCode: 400));
            if (Radius is { } miles && !RoleQuery.RadiusOptions.Contains(miles))
                return (null, Results.Problem($"radius must be {string.Join(", ", RoleQuery.RadiusOptions)} (miles).", statusCode: 400));
        }
        else if (Radius is not null || Remote is not null || Unlocated is not null)
            return (null, Results.Problem("radius, remote and unlocated need near (a town, city or postcode district).", statusCode: 400));

        return (new RoleQuery(MinScore, Q, Categories.Find(Category)?.Key, Sponsor == true, workMode, Contract, ir35, verdict,
            Radius: Radius, IncludeRemote: Remote ?? true, IncludeUnlocated: Unlocated == true), null);
    }

    // Enum.TryParse also accepts numbers ("2"), which would make "mode=2" a valid filter: names only.
    private static bool TryNamedEnum<T>(string value, out T parsed) where T : struct, Enum =>
        Enum.TryParse(value, ignoreCase: true, out parsed) && !int.TryParse(value, out _);
}
