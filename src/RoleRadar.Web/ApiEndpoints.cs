using RoleRadar.Core;
using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Web;

/// <summary>The public JSON API under /api and the RSS feed. Both are rate limited and cached for 60 seconds.</summary>
public static class ApiEndpoints
{
    public static void MapRoleRadarApi(this WebApplication app)
    {
        var api = app.MapGroup("/api").RequireRateLimiting("api").CacheOutput("api").WithTags("RoleRadar");
        // Every endpoint takes an optional category key (see /api/categories); leave it out for all of UK tech.

        api.MapGet("/categories", () => Categories.All.Select(c => new { c.Key, c.Name, c.Searches }))
            .WithSummary("The job categories Role Radar tracks, with the job-board searches behind each.");

        api.MapGet("/stats", async (MarketSnapshotService s, string? category, CancellationToken ct) =>
                UnknownCategory(category) ? BadCategory() : Results.Ok((await s.GetAsync(ct)).StatsFor(Categories.Find(category)?.Key)))
            .WithSummary("Market numbers, for all of UK tech or one category: adverts, distinct roles, duplicate, agency and hidden-salary shares.");

        api.MapGet("/roles", async (MarketSnapshotService s, int? minScore, string? q, string? category, bool? sponsor, string? mode, bool? contract, string? ir35, string? verdict, CancellationToken ct) =>
            {
                var (query, error) = ParseQuery(minScore, q, category, sponsor, mode, contract, ir35, verdict);
                if (error is not null) return error;
                var snapshot = await s.GetAsync(ct);
                return Results.Ok(query!.Apply(snapshot.Roles.Where(r => s.IsLive(r.Cluster))).Select(RoleSummary.From).ToList());
            })
            .WithSummary("Live roles, best signal first. Filter by category, minimum score (0-100), a title search (q), sponsor=true for employers licensed to sponsor Skilled Worker visas, mode=remote|hybrid|office, contract=true|false, ir35=outside|inside and verdict=likelyreal|mixedsignals|treatwithcaution.");

        api.MapGet("/history", async (MarketHistoryService h, int? days, string? category, CancellationToken ct) =>
                UnknownCategory(category) ? BadCategory() : Results.Ok(await h.GetAsync(days ?? 90, Categories.Find(category)?.Key, ct)))
            .WithSummary("The market day by day (default last 90 days, at most 366), for all of UK tech or one category: live roles, new roles, shares, median pay and skill counts. Backfilled days were rebuilt from stored adverts.");

        // RSS for any search: a saved search becomes an alert in any feed reader, with no accounts or emails.
        app.MapGet("/feed.xml", async (HttpContext http, MarketSnapshotService s, TimeProvider clock, Microsoft.Extensions.Options.IOptions<RoleRadarOptions> options, int? minScore, string? q, string? category, bool? sponsor, string? mode, bool? contract, string? ir35, string? verdict, CancellationToken ct) =>
            {
                var (query, error) = ParseQuery(minScore, q, category, sponsor, mode, contract, ir35, verdict);
                if (error is not null) return error;
                var snapshot = await s.GetAsync(ct);
                var root = Uri.TryCreate(options.Value.PublicUrl?.TrimEnd('/') + "/", UriKind.Absolute, out var configured) && configured.Scheme == Uri.UriSchemeHttps
                    ? configured
                    : new Uri($"{http.Request.Scheme}://{http.Request.Host}{http.Request.PathBase}/");
                var feed = RssFeed.Build(snapshot.Roles.Where(r => s.IsLive(r.Cluster)), root, query!, clock.GetUtcNow());
                return Results.Text(feed.Declaration + Environment.NewLine + feed.ToString(), "application/rss+xml; charset=utf-8");
            })
            .RequireRateLimiting("api").CacheOutput("api").ExcludeFromDescription();
    }

    /// <summary>
    /// Turns the shared filter parameters into a <see cref="RoleQuery"/>, or a 400 naming the bad one.
    /// Unknown values are refused rather than silently meaning "everything".
    /// </summary>
    internal static (RoleQuery? Query, IResult? Error) ParseQuery(int? minScore, string? q, string? category, bool? sponsor,
        string? mode, bool? contract, string? ir35, string? verdict)
    {
        if (UnknownCategory(category)) return (null, BadCategory());

        WorkMode? workMode = null;
        if (!string.IsNullOrWhiteSpace(mode))
        {
            if (!TryNamedEnum<WorkMode>(mode, out var m) || m == WorkMode.Unknown)
                return (null, Results.Problem("mode must be remote, hybrid or office.", statusCode: 400));
            workMode = m;
        }

        Ir35? ir35Status = ir35?.ToLowerInvariant() switch { null or "" => null, "outside" => Ir35.Outside, "inside" => Ir35.Inside, _ => Ir35.Unknown };
        if (ir35Status == Ir35.Unknown) return (null, Results.Problem("ir35 must be outside or inside.", statusCode: 400));

        Verdict? verdictValue = null;
        if (!string.IsNullOrWhiteSpace(verdict))
        {
            if (!TryNamedEnum<Verdict>(verdict, out var v))
                return (null, Results.Problem("verdict must be likelyreal, mixedsignals or treatwithcaution.", statusCode: 400));
            verdictValue = v;
        }

        return (new RoleQuery(minScore, q, Categories.Find(category)?.Key, sponsor == true, workMode, contract, ir35Status, verdictValue), null);
    }

    // Enum.TryParse also accepts numbers ("2"), which would make "mode=2" a valid filter: names only.
    private static bool TryNamedEnum<T>(string value, out T parsed) where T : struct, Enum =>
        Enum.TryParse(value, ignoreCase: true, out parsed) && !int.TryParse(value, out _);

    private static bool UnknownCategory(string? category) =>
        !string.IsNullOrEmpty(category) && !string.Equals(category, "all", StringComparison.OrdinalIgnoreCase) && Categories.Find(category) is null;

    private static IResult BadCategory() => Results.Problem("Unknown category. GET /api/categories lists the keys.", statusCode: 400);
}
