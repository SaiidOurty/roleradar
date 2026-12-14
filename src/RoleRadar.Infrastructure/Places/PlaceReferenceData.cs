using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using RoleRadar.Core;

namespace RoleRadar.Infrastructure.Places;

/// <summary>
/// The two files shipped with the app that place names are located from: the ONS list of UK council districts and the
/// reviewed corrections (Places/Data). Both are read once and kept; changing either changes <see cref="Version"/>,
/// which makes every stored result be checked again.
/// </summary>
public sealed class PlaceReferenceData
{
    private const string DistrictsFile = "uk-districts.csv";
    private const string CorrectionsFile = "place-corrections.csv";

    private readonly IReadOnlyDictionary<string, UkDistrict> districts;
    private readonly IReadOnlyDictionary<string, PlaceCorrection> corrections;

    public PlaceReferenceData(IEnumerable<string> districtLines, IEnumerable<string> correctionLines, string filesHash)
    {
        districts = Rows(districtLines)
            .Select(f => new UkDistrict(f[0], f[1], new(Number(f[2]), Number(f[3])), Number(f[4])))
            .ToDictionary(d => PlaceLocator.DistrictKey(d.Name));
        corrections = Rows(correctionLines)
            .Select(f => new PlaceCorrection(f[0], f[1].Length == 0 ? null : new GeoPoint(Number(f[1]), Number(f[2])), f[3], f[4]))
            .ToDictionary(c => PlaceLocator.Key(c.Name));
        Version = $"{PlaceLocator.RulesVersion}.{filesHash}";
    }

    /// <summary>The files embedded in this assembly.</summary>
    public static PlaceReferenceData Load()
    {
        // Line endings normalised first, so a checkout with Windows line endings gives the same version.
        var districtText = Resource(DistrictsFile).ReplaceLineEndings("\n");
        var correctionText = Resource(CorrectionsFile).ReplaceLineEndings("\n");
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(districtText + "\n" + correctionText)))[..12].ToLowerInvariant();
        return new(Lines(districtText), Lines(correctionText), hash);
    }

    /// <summary>The rules version and the files' hash: a stored result made under another version is checked again.</summary>
    public string Version { get; }

    public IReadOnlyCollection<UkDistrict> Districts => districts.Values.ToList();
    public IReadOnlyCollection<PlaceCorrection> Corrections => corrections.Values.ToList();

    public UkDistrict? DistrictFor(string name) => districts.GetValueOrDefault(PlaceLocator.DistrictKey(name));
    public PlaceCorrection? CorrectionFor(string name) => corrections.GetValueOrDefault(PlaceLocator.Key(name));

    // Lines starting with '#' are notes (source, licence); the first remaining line is the header.
    private static IEnumerable<List<string>> Rows(IEnumerable<string> lines) =>
        Csv.Read(lines.Where(l => l.Length > 0 && !l.StartsWith('#'))).Skip(1);

    private static double Number(string text) => double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);

    private static IEnumerable<string> Lines(string text) => text.Split('\n');

    /// <summary>One of the files in Places/Data, embedded in this assembly.</summary>
    internal static string Resource(string file)
    {
        var assembly = typeof(PlaceReferenceData).Assembly;
        var name = assembly.GetManifestResourceNames().Single(n => n.EndsWith("." + file, StringComparison.Ordinal));
        using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
        return reader.ReadToEnd();
    }
}
