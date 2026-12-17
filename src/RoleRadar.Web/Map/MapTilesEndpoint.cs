using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Net.Http.Headers;

namespace RoleRadar.Web.Map;

/// <summary>
/// Serves the map archive (<see cref="MapTiles.Route"/>) only in byte ranges, as the map script reads it; 404 without
/// it. The archive is large (about 306 MB), so it can't be downloaded whole: a read without a Range header, or of more
/// than <see cref="MaxRangeBytes"/>, is refused, and each visitor has a per-minute allowance.
/// </summary>
public static class MapTilesEndpoint
{
    /// <summary>
    /// The largest read allowed. The 2026-12-17 UK archive's largest tile is 252 KB and its largest directory 11 KB
    /// (the median tile is 11 KB), so 4 MiB leaves ample room for any rebuild while stopping bulk copying.
    /// </summary>
    public const long MaxRangeBytes = 4 * 1024 * 1024;

    /// <summary>
    /// Map reads allowed per visitor (client IP, after forwarded headers) a minute. Measured with the real map script and
    /// archive (2026-12-17): opening the map and zooming into a city takes about 100 reads; a deliberately busy session
    /// (repeated zooming and long pans, full-window map) peaked at 519 in under a minute. 1,200 is over twice that peak,
    /// with room for a few people sharing one office IP. See docs/map-tiles.md.
    /// </summary>
    public const int RequestsPerMinute = 1_200;

    private const string RateLimitPolicy = "map-tiles";

    /// <summary>The map file service and its per-visitor limit. Needs <c>AddRateLimiter</c> and <c>UseRateLimiter</c>.</summary>
    public static IServiceCollection AddRoleRadarMapTiles(this IServiceCollection services)
    {
        services.AddSingleton<MapTiles>();
        services.Configure<RateLimiterOptions>(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy(RateLimitPolicy, http => RateLimitPartition.GetFixedWindowLimiter(
                http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = RequestsPerMinute, Window = TimeSpan.FromMinutes(1) }));
        });
        return services;
    }

    public static IEndpointRouteBuilder MapRoleRadarMapTiles(this IEndpointRouteBuilder app)
    {
        // HEAD too: it's how a check (or a client) learns the size and range support without downloading the file.
        app.MapMethods(MapTiles.Route, [HttpMethods.Get, HttpMethods.Head], (MapTiles tiles, HttpContext http) =>
        {
            if (!tiles.IsAvailable) return Results.NotFound();
            var info = new FileInfo(tiles.Path!);
            if (HttpMethods.IsGet(http.Request.Method) && RangeProblem(http.Request, info.Length) is { } problem)
                return Results.Text(problem, statusCode: StatusCodes.Status400BadRequest);

            // The archive changes only when it is rebuilt and uploaded again; a day's caching spares range requests.
            http.Response.Headers.CacheControl = "public, max-age=86400";
            return Results.File(info.FullName, "application/octet-stream",
                lastModified: info.LastWriteTimeUtc,
                entityTag: new EntityTagHeaderValue($"\"{info.Length:x}-{info.LastWriteTimeUtc.Ticks:x}\""),
                enableRangeProcessing: true);
        }).RequireRateLimiting(RateLimitPolicy).ExcludeFromDescription();
        return app;
    }

    /// <summary>Why a read is refused (not one byte range, or one over the limit); null when it can be served.</summary>
    private static string? RangeProblem(HttpRequest request, long fileLength)
    {
        const string Rule = "The map file is read in byte ranges (Range: bytes=start-end), one range of at most 4 MiB per request.";
        var range = request.GetTypedHeaders().Range;
        if (range is null || !range.Unit.Equals("bytes", StringComparison.OrdinalIgnoreCase) || range.Ranges.Count != 1)
            return Rule;

        var r = range.Ranges.Single();
        var length = (r.From, r.To) switch
        {
            (null, { } suffix) => Math.Min(suffix, fileLength),                    // the last N bytes
            ({ } from, null) => fileLength - from,                                  // from there to the end
            ({ } from, { } to) => Math.Min(to, fileLength - 1) - from + 1,
            _ => long.MaxValue,
        };
        // A range starting past the end comes out negative here; the file result answers it with 416 as usual.
        return length > MaxRangeBytes ? Rule : null;
    }
}
