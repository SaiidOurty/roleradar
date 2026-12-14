// Builds src/RoleRadar.Infrastructure/Places/Data/gb-postcode-districts.csv from OS Code-Point Open (CSV edition).
//
// Usage (from the repo root, with the Code-Point Open zip unpacked somewhere outside the repo):
//   dotnet run tools/postcode-districts/generate.cs -- <unpacked folder> <release, e.g. 2026-11> > src/RoleRadar.Infrastructure/Places/Data/gb-postcode-districts.csv
//
// Download: https://api.os.uk/downloads/v1/products/CodePointOpen/downloads?area=GB&format=CSV&redirect (codepo_gb.zip,
// Open Government Licence; the release is "version" at https://api.os.uk/downloads/v1/products/CodePointOpen). The folder
// must hold Data/CSV/*.csv and Doc/metadata.txt.
//
// For each postcode district (the outward code: "CB2" of "CB2 1TN") it averages the National Grid points of the
// district's postcode units, then converts the average to latitude and longitude (WGS84). Units without a position
// (positional quality 90, or a 0,0 grid reference) are skipped, and a district with none is left out of the file, so
// the app answers "not found" for it. Great Britain only: Code-Point Open has no Northern Ireland (BT) postcodes.
//
// Last run: Code-Point Open 2026-11 (dataset 2021.4.0, copyright date 2026-10-19, Royal Mail update 2026-10-16),
// codepo_gb.zip md5 4c0935d67129402dd0719e063676d9ae.

using System.Globalization;

if (args.Length != 2)
{
    Console.Error.WriteLine("usage: dotnet run tools/postcode-districts/generate.cs -- <unpacked Code-Point Open folder> <release, e.g. 2026-11>");
    return 1;
}
var (root, release) = (args[0], args[1]);
var metadata = File.ReadAllLines(Path.Combine(root, "Doc", "metadata.txt"));
string Meta(string key) => metadata.FirstOrDefault(l => l.StartsWith(key, StringComparison.Ordinal))?[(key.Length)..].Trim(' ', ':') ?? "?";

var sums = new SortedDictionary<string, (double E, double N, int Count)>(StringComparer.Ordinal);
int units = 0, unplaced = 0;
foreach (var file in Directory.GetFiles(Path.Combine(root, "Data", "CSV"), "*.csv").Order(StringComparer.Ordinal))
{
    foreach (var line in File.ReadLines(file))
    {
        var f = line.Split(',');
        if (f.Length < 4) continue;
        units++;
        var postcode = f[0].Trim('"');
        var district = postcode.Length > 3 ? postcode[..^3].Trim() : postcode;   // the inward code is always 3 characters
        var quality = int.Parse(f[1], CultureInfo.InvariantCulture);
        var e = double.Parse(f[2], CultureInfo.InvariantCulture);
        var n = double.Parse(f[3], CultureInfo.InvariantCulture);
        if (quality == 90 || (e == 0 && n == 0)) { unplaced++; continue; }
        var s = sums.GetValueOrDefault(district);
        sums[district] = (s.E + e, s.N + n, s.Count + 1);
    }
}

var output = Console.Out;
output.NewLine = "\n";
output.WriteLine("# Great Britain postcode districts (outward codes): the average position of each district's postcode units, in WGS84.");
output.WriteLine($"# Source: OS Code-Point Open {release} (dataset {Meta("DATASET VERSION NUMBER")}, copyright date {Meta("COPYRIGHT DATE")}, Royal Mail update {Meta("RM UPDATE DATE")}), built by tools/postcode-districts/generate.cs.");
output.WriteLine("# Contains OS data (c) Crown copyright and database right 2026. Contains Royal Mail data (c) Royal Mail copyright and database right 2026.");
output.WriteLine("# Contains National Statistics data (c) Crown copyright and database right 2026. Open Government Licence v3.0.");
output.WriteLine($"# {sums.Count} districts from {units - unplaced} positioned postcode units ({unplaced} without a position skipped). No Northern Ireland (BT) postcodes.");
output.WriteLine("district,latitude,longitude,postcodes");
foreach (var (district, s) in sums)
{
    var (lat, lon) = Osgb.ToWgs84(s.E / s.Count, s.N / s.Count);
    output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{district},{lat:F5},{lon:F5},{s.Count}"));
}
Console.Error.WriteLine($"{sums.Count} districts, {units} units, {unplaced} without a position");
return 0;

/// <summary>
/// British National Grid (OSGB36, Airy 1830) eastings and northings to WGS84 latitude and longitude: the inverse
/// Transverse Mercator projection, then a Helmert transformation. Accurate to about 5 metres, far finer than a district.
/// Formulas from the Ordnance Survey's "A guide to coordinate systems in Great Britain".
/// </summary>
static class Osgb
{
    public static (double Latitude, double Longitude) ToWgs84(double easting, double northing)
    {
        var (lat, lon) = GridToOsgb36(easting, northing);
        return Helmert(lat, lon);
    }

    private static (double Lat, double Lon) GridToOsgb36(double E, double N)
    {
        const double a = 6377563.396, b = 6356256.909;            // Airy 1830
        const double F0 = 0.9996012717;                           // scale factor on the central meridian
        const double lat0 = 49 * Math.PI / 180, lon0 = -2 * Math.PI / 180;
        const double N0 = -100000, E0 = 400000;
        var e2 = 1 - b * b / (a * a);
        var n = (a - b) / (a + b);
        double n2 = n * n, n3 = n * n * n;

        var lat = lat0;
        double M = 0;
        do
        {
            lat = (N - N0 - M) / (a * F0) + lat;
            var Ma = (1 + n + 5.0 / 4 * n2 + 5.0 / 4 * n3) * (lat - lat0);
            var Mb = (3 * n + 3 * n2 + 21.0 / 8 * n3) * Math.Sin(lat - lat0) * Math.Cos(lat + lat0);
            var Mc = (15.0 / 8 * n2 + 15.0 / 8 * n3) * Math.Sin(2 * (lat - lat0)) * Math.Cos(2 * (lat + lat0));
            var Md = 35.0 / 24 * n3 * Math.Sin(3 * (lat - lat0)) * Math.Cos(3 * (lat + lat0));
            M = b * F0 * (Ma - Mb + Mc - Md);
        }
        while (N - N0 - M >= 0.00001);

        double sin = Math.Sin(lat), cos = Math.Cos(lat), tan = Math.Tan(lat);
        var nu = a * F0 / Math.Sqrt(1 - e2 * sin * sin);
        var rho = a * F0 * (1 - e2) / Math.Pow(1 - e2 * sin * sin, 1.5);
        var eta2 = nu / rho - 1;
        double tan2 = tan * tan, tan4 = tan2 * tan2, tan6 = tan4 * tan2;
        double sec = 1 / cos, nu3 = nu * nu * nu, nu5 = nu3 * nu * nu, nu7 = nu5 * nu * nu;
        var VII = tan / (2 * rho * nu);
        var VIII = tan / (24 * rho * nu3) * (5 + 3 * tan2 + eta2 - 9 * tan2 * eta2);
        var IX = tan / (720 * rho * nu5) * (61 + 90 * tan2 + 45 * tan4);
        var X = sec / nu;
        var XI = sec / (6 * nu3) * (nu / rho + 2 * tan2);
        var XII = sec / (120 * nu5) * (5 + 28 * tan2 + 24 * tan4);
        var XIIA = sec / (5040 * nu7) * (61 + 662 * tan2 + 1320 * tan4 + 720 * tan6);
        var dE = E - E0;
        double dE2 = dE * dE, dE3 = dE2 * dE, dE4 = dE2 * dE2, dE5 = dE3 * dE2, dE6 = dE3 * dE3, dE7 = dE5 * dE2;
        return (lat - VII * dE2 + VIII * dE4 - IX * dE6, lon0 + X * dE - XI * dE3 + XII * dE5 - XIIA * dE7);
    }

    /// <summary>OSGB36 latitude/longitude to WGS84, through Cartesian coordinates and the OS's 7-parameter Helmert shift.</summary>
    private static (double, double) Helmert(double lat, double lon)
    {
        // OSGB36 (Airy 1830) to Cartesian.
        const double a1 = 6377563.396, b1 = 6356256.909;
        var e2 = 1 - b1 * b1 / (a1 * a1);
        var nu = a1 / Math.Sqrt(1 - e2 * Math.Sin(lat) * Math.Sin(lat));
        var x1 = nu * Math.Cos(lat) * Math.Cos(lon);
        var y1 = nu * Math.Cos(lat) * Math.Sin(lon);
        var z1 = (1 - e2) * nu * Math.Sin(lat);

        // OSGB36 to WGS84: the published WGS84-to-OSGB36 parameters, negated.
        const double tx = 446.448, ty = -125.157, tz = 542.060;
        const double s = -20.4894e-6;
        const double rxs = 0.1502, rys = 0.2470, rzs = 0.8421;   // arc seconds
        double rx = rxs * Math.PI / (180 * 3600), ry = rys * Math.PI / (180 * 3600), rz = rzs * Math.PI / (180 * 3600);
        var x2 = tx + (1 + s) * x1 + -rz * y1 + ry * z1;
        var y2 = ty + rz * x1 + (1 + s) * y1 + -rx * z1;
        var z2 = tz + -ry * x1 + rx * y1 + (1 + s) * z1;

        // Cartesian to WGS84 (GRS80 ellipsoid) latitude and longitude.
        const double a2 = 6378137.000, b2 = 6356752.3141;
        var e22 = 1 - b2 * b2 / (a2 * a2);
        var p = Math.Sqrt(x2 * x2 + y2 * y2);
        var phi = Math.Atan2(z2, p * (1 - e22));
        for (var i = 0; i < 10; i++)
        {
            var nu2 = a2 / Math.Sqrt(1 - e22 * Math.Sin(phi) * Math.Sin(phi));
            phi = Math.Atan2(z2 + e22 * nu2 * Math.Sin(phi), p);
        }
        return (phi * 180 / Math.PI, Math.Atan2(y2, x2) * 180 / Math.PI);
    }
}
