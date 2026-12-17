using Microsoft.Net.Http.Headers;

namespace RoleRadar.Web.Map;

/// <summary>Serves the map archive (<see cref="MapTiles.Route"/>) in byte ranges, as the map script reads it; 404 without it.</summary>
public static class MapTilesEndpoint
{
    public static IEndpointRouteBuilder MapRoleRadarMapTiles(this IEndpointRouteBuilder app)
    {
        // HEAD too: it's how a check (or a client) learns the size and range support without downloading the file.
        app.MapMethods(MapTiles.Route, [HttpMethods.Get, HttpMethods.Head], (MapTiles tiles, HttpContext http) =>
        {
            if (!tiles.IsAvailable) return Results.NotFound();
            var info = new FileInfo(tiles.Path!);
            // The archive changes only when it is rebuilt and uploaded again; a day's caching spares range requests.
            http.Response.Headers.CacheControl = "public, max-age=86400";
            return Results.File(info.FullName, "application/octet-stream",
                lastModified: info.LastWriteTimeUtc,
                entityTag: new EntityTagHeaderValue($"\"{info.Length:x}-{info.LastWriteTimeUtc.Ticks:x}\""),
                enableRangeProcessing: true);
        }).ExcludeFromDescription();
        return app;
    }
}
