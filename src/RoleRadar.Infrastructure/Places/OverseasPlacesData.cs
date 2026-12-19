using RoleRadar.Core;

namespace RoleRadar.Infrastructure.Places;

/// <summary>
/// Reads the reviewed overseas places shipped with the app (Places/Data/overseas-places.csv, #83). The file is versioned
/// on its own: it isn't part of <see cref="PlaceReferenceData.Version"/>, so editing it never re-checks place names.
/// </summary>
public static class OverseasPlacesData
{
    private const string File = "overseas-places.csv";

    public static OverseasAdverts Load() => Parse(PlaceReferenceData.Resource(File).ReplaceLineEndings("\n").Split('\n'));

    // Lines starting with '#' are notes (source, review); the first remaining line is the header.
    public static OverseasAdverts Parse(IEnumerable<string> lines) =>
        new(Csv.Read(lines.Where(l => l.Length > 0 && !l.StartsWith('#'))).Skip(1)
            .Select(f => new OverseasPlace(f[0], f[1], bool.Parse(f[2]), f[3]))
            .ToList());
}
