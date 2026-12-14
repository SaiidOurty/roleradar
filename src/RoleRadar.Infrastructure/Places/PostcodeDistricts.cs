using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using RoleRadar.Core;

namespace RoleRadar.Infrastructure.Places;

/// <summary>
/// The centres of Great Britain's postcode districts ("CB2"), shipped with the app (Places/Data/gb-postcode-districts.csv,
/// built from OS Code-Point Open by tools/postcode-districts/generate.cs). A visitor's postcode is answered from here,
/// with no call to any service. Northern Ireland (BT) isn't in it: Code-Point Open covers Great Britain only.
/// Versioned on its own (<see cref="Version"/>): updating it never re-checks the adverts' places.
/// </summary>
public sealed class PostcodeDistricts
{
    private const string File = "gb-postcode-districts.csv";
    private readonly IReadOnlyDictionary<string, GeoPoint> centres;

    public PostcodeDistricts(IEnumerable<string> lines, string version)
    {
        centres = Csv.Read(lines.Where(l => l.Length > 0 && !l.StartsWith('#'))).Skip(1)
            .ToDictionary(f => f[0], f => new GeoPoint(Number(f[1]), Number(f[2])), StringComparer.OrdinalIgnoreCase);
        Version = version;
    }

    /// <summary>The file embedded in this assembly.</summary>
    public static PostcodeDistricts Load()
    {
        var text = PlaceReferenceData.Resource(File).ReplaceLineEndings("\n");
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..12].ToLowerInvariant();
        return new(text.Split('\n'), hash);
    }

    /// <summary>A hash of the file: which edition the answers came from.</summary>
    public string Version { get; }

    public int Count => centres.Count;
    public IEnumerable<KeyValuePair<string, GeoPoint>> All => centres;

    /// <summary>The district's centre, or null for one that isn't in Great Britain's list (or has no located postcode).</summary>
    public GeoPoint? CentreOf(string district) => centres.TryGetValue(district, out var point) ? point : null;

    /// <summary>Northern Ireland's districts start "BT"; they're looked up from postcodes.io instead.</summary>
    public static bool IsNorthernIreland(string district) => district.StartsWith("BT", StringComparison.OrdinalIgnoreCase);

    private static double Number(string text) => double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
}
