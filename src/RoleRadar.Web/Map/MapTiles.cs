using System.Text;
using Microsoft.Extensions.Options;
using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Web.Map;

/// <summary>
/// The UK basemap for the roles map (#88): one PMTiles archive, kept outside the image on a volume
/// (<see cref="RoleRadarOptions.MapFile"/>) and served by <see cref="MapTilesEndpoint"/> in byte ranges. When the file is
/// missing or isn't a PMTiles archive the map view is hidden and a warning is logged once; the list is never affected.
/// The check is repeated at most once a minute, so a file uploaded later is picked up without a restart.
/// </summary>
public sealed class MapTiles(IOptions<RoleRadarOptions> options, ILogger<MapTiles> log, TimeProvider clock)
{
    /// <summary>Where the page's map script reads the archive.</summary>
    public const string Route = "/map/uk.pmtiles";

    private static readonly TimeSpan CheckEvery = TimeSpan.FromMinutes(1);
    private static readonly byte[] Magic = Encoding.ASCII.GetBytes("PMTiles");
    private const byte SpecVersion = 3;

    private readonly Lock _gate = new();
    private DateTimeOffset _checkedAt = DateTimeOffset.MinValue;
    private string? _problem = "not checked";
    private bool _warned;

    /// <summary>The archive's path, as configured.</summary>
    public string? Path => options.Value.MapFile;

    /// <summary>The map file is there and is a PMTiles archive: the Map view can be offered.</summary>
    public bool IsAvailable
    {
        get
        {
            lock (_gate)
            {
                var now = clock.GetUtcNow();
                if (now - _checkedAt >= CheckEvery)
                {
                    _checkedAt = now;
                    var problem = Problem(Path);
                    if (problem is not null && (!_warned || problem != _problem))
                    {
                        log.LogWarning("Map file {MapFile} {Problem}: the map view is hidden; the role list is unaffected",
                            Path ?? "(RoleRadar:MapFile not set)", problem);
                        _warned = true;
                    }
                    else if (problem is null && _problem is not null && _warned)
                        log.LogInformation("Map file {MapFile} is readable again: the map view is back", Path);
                    _problem = problem;
                }
                return _problem is null;
            }
        }
    }

    /// <summary>Why the file can't be used, in words; null when it can.</summary>
    private static string? Problem(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "is not configured";
        try
        {
            using var file = File.OpenRead(path);
            Span<byte> header = stackalloc byte[8];
            if (file.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) < header.Length
                || !header[..7].SequenceEqual(Magic) || header[7] != SpecVersion)
                return "is not a PMTiles version 3 archive";
            return null;
        }
        catch (FileNotFoundException) { return "is missing"; }
        catch (DirectoryNotFoundException) { return "is missing"; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return $"can't be read ({e.GetType().Name})"; }
    }
}
