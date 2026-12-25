using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>A place a name search found (OS Open Names via postcodes.io): its names, kind and where it is.</summary>
/// <param name="Type">"City", "Town", "Village", "Suburban Area", "Hamlet" or "Other Settlement".</param>
/// <param name="District">The council district it lies in, as the search spells it ("Waverley", "Gwynedd - Gwynedd").</param>
/// <param name="County">The county or unitary authority it lies in.</param>
/// <param name="Country">England, Wales, Scotland or Northern Ireland, when the search gives it: labels name it for places outside England (#70).</param>
public sealed record PlaceCandidate(string Name, string? OtherName, string Type, string? District, string? County, GeoPoint Point, string? Country = null);

/// <summary>A UK council district (local authority) from the ONS list: code, name, centre and area in km².</summary>
public sealed record UkDistrict(string Code, string Name, GeoPoint Centre, double AreaKm2);

/// <summary>
/// A person's reviewed decision for a name, with why and how they know: where it is, or that it should have no
/// coordinates (null) because the adverts don't say which of several places it is, or it isn't in the UK.
/// </summary>
public sealed record PlaceCorrection(string Name, GeoPoint? Point, string Reason, string Evidence);

/// <summary>How a place name was located, or why it wasn't.</summary>
public enum PlaceOutcome
{
    Corrected,
    /// <summary>A person reviewed it and decided it should have no coordinates.</summary>
    ReviewedNoPlace,
    Town,
    District,
    Ambiguous,
    NeedsReview,
    DistrictTooLarge,
    TooBroad,
    NotFound,
}

/// <summary>Coordinates for a place name, or the reason there are none.</summary>
public sealed record PlaceMatch(PlaceOutcome Outcome, GeoPoint? Point)
{
    public bool Located => Point is not null;

    /// <summary>
    /// For a town chosen by name alone (not confirmed by a council district or a person): how many other places share
    /// its exact name. Above 0, a person should check the adverts mean that town (see <see cref="NeedsReview"/>).
    /// </summary>
    public int SharesNameWith { get; init; }

    /// <summary>The places sharing the name, described for the reviewer ("Village in Dorset"). Only set as the match is made.</summary>
    public IReadOnlyList<string> Alternatives { get; init; } = [];

    /// <summary>A town chosen although other places share its name: still placed, but listed for a person to check.</summary>
    public bool NeedsReview => Outcome == PlaceOutcome.Town && SharesNameWith > 0;

    /// <summary>A person's decision (see <see cref="PlaceCorrection"/>), not the rules'.</summary>
    public bool Reviewed => Outcome is PlaceOutcome.Corrected or PlaceOutcome.ReviewedNoPlace;

    /// <summary>
    /// How far to trust it: a person's correction, then a city or town, then a district centre. Stored coordinates are
    /// only ever replaced by a result at least as trustworthy.
    /// </summary>
    public int Confidence => Outcome switch
    {
        PlaceOutcome.Corrected => 3,
        PlaceOutcome.Town => 2,
        PlaceOutcome.District => 1,
        _ => 0,
    };

    /// <summary>
    /// Whether this result should replace what's stored. A person's decision always does. Otherwise stored coordinates
    /// are only replaced by coordinates at least as trustworthy, never by an ambiguous, unfound or weaker answer.
    /// </summary>
    public bool Replaces(PlaceMatch? stored) =>
        stored is null || Reviewed || !stored.Located || (Located && Confidence >= stored.Confidence);

    public static PlaceMatch Corrected(GeoPoint point) => new(PlaceOutcome.Corrected, point);
    public static PlaceMatch Town(GeoPoint point) => new(PlaceOutcome.Town, point);
    public static PlaceMatch District(GeoPoint point) => new(PlaceOutcome.District, point);
    public static PlaceMatch Unlocated(PlaceOutcome reason) => new(reason, null);
}

/// <summary>
/// Gives a place name (as <see cref="UkPlace.Name"/> writes it) coordinates, or a reason it has none. A wrong place is
/// worse than none: anything a person would have to guess stays unlocated. In order:
/// <list type="number">
/// <item>A reviewed correction wins: its coordinates, or none when a person decided the name can't be placed.</item>
/// <item>A council district: the city or town of that name inside it if there is one, otherwise the district's centre,
/// unless the district is too large (over <see cref="MaxDistrictAreaKm2"/>) for its centre to mean anything.</item>
/// <item>A county, region or country is too broad.</item>
/// <item>Otherwise the one city or town of exactly that name. Two of them are ambiguous; only villages, suburbs or
/// hamlets of that name need a person to review them; no exact match is not found. When other places share the
/// chosen town's name, it is still placed, and <see cref="PlaceMatch.SharesNameWith"/> lists it for review.</item>
/// </list>
/// </summary>
public static partial class PlaceLocator
{
    /// <summary>Bump when these rules change, so stored results are checked again under the new ones.</summary>
    /// <remarks>2: town matches record how many other places share their name (#42).</remarks>
    public const int RulesVersion = 2;

    /// <summary>A district larger than this (km²) has a centre too far from most of it to place a job by.</summary>
    public const double MaxDistrictAreaKm2 = 1500;

    private static readonly Dictionary<string, int> TownRanks = new(StringComparer.OrdinalIgnoreCase) { ["City"] = 0, ["Town"] = 1 };

    /// <summary>Whether a name search could change the answer: not for a reviewed name or a broad area.</summary>
    public static bool NeedsSearch(string name, PlaceCorrection? correction, UkDistrict? district) =>
        correction is null && (district is not null || !UkPlace.IsBroadArea(name));

    public static PlaceMatch Locate(string name, PlaceCorrection? correction, UkDistrict? district, IReadOnlyList<PlaceCandidate> candidates)
    {
        if (correction is not null)
            return correction.Point is { } point ? PlaceMatch.Corrected(point) : PlaceMatch.Unlocated(PlaceOutcome.ReviewedNoPlace);

        var key = Key(name);
        var towns = candidates
            .Where(c => TownRanks.ContainsKey(c.Type) && (Key(c.Name) == key || (c.OtherName is { } other && Key(other) == key)))
            .ToList();

        if (district is not null)
        {
            var own = DistrictKey(district.Name);
            var inside = towns.Where(c => DistrictKey(c.District) == own || DistrictKey(c.County) == own).ToList();
            if (inside.Count == 1) return PlaceMatch.Town(inside[0].Point);
            return district.AreaKm2 <= MaxDistrictAreaKm2
                ? PlaceMatch.District(district.Centre)
                : PlaceMatch.Unlocated(PlaceOutcome.DistrictTooLarge);
        }

        if (UkPlace.IsBroadArea(name)) return PlaceMatch.Unlocated(PlaceOutcome.TooBroad);

        if (towns.Count == 0)
        {
            var any = candidates.Any(c => Key(c.Name) == key || (c.OtherName is { } other && Key(other) == key));
            return PlaceMatch.Unlocated(any ? PlaceOutcome.NeedsReview : PlaceOutcome.NotFound);
        }
        var best = towns.Min(c => TownRanks[c.Type]);
        var top = towns.Where(c => TownRanks[c.Type] == best).ToList();
        if (top.Count != 1) return PlaceMatch.Unlocated(PlaceOutcome.Ambiguous);
        var others = candidates
            .Where(c => c != top[0] && (Key(c.Name) == key || (c.OtherName is { } other && Key(other) == key)))
            .Select(c => (c.County ?? c.District) is { } area ? $"{c.Type} in {area}" : c.Type)
            .ToList();
        return PlaceMatch.Town(top[0].Point) with { SharesNameWith = others.Count, Alternatives = others };
    }

    /// <summary>
    /// A place name in one form for comparing and storing: lower case, "&amp;" as "and", without dots and apostrophes,
    /// hyphens as spaces ("St. Albans" = "st albans", "Chester-le-Street" = "chester le street").
    /// </summary>
    public static string Key(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        var text = name.ToLowerInvariant().Replace("&", " and ").Replace(".", "").Replace("'", "").Replace("’", "").Replace(",", " ");
        return Spaces().Replace(text.Replace('-', ' '), " ").Trim();
    }

    /// <summary>
    /// A district name in one form, whichever way it's written: "Bristol, City of", "The City of Brighton and Hove",
    /// "Glasgow City" and "City of Edinburgh" become "bristol", "brighton and hove", "glasgow" and "edinburgh". Welsh
    /// areas written in both languages ("Sir Benfro - Pembrokeshire") use the English name, as the ONS does.
    /// </summary>
    public static string DistrictKey(string? name)
    {
        var key = Key(name?.Split(" - ")[^1]);
        foreach (var prefix in new[] { "the city of ", "city of ", "the " })
            if (key.StartsWith(prefix, StringComparison.Ordinal)) key = key[prefix.Length..];
        foreach (var suffix in new[] { " city of", " county of", " city" })
            if (key.EndsWith(suffix, StringComparison.Ordinal)) key = key[..^suffix.Length];
        return key;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
