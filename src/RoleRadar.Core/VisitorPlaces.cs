namespace RoleRadar.Core;

/// <summary>
/// Turns a place search into a visitor's location, under the same rules adverts are placed by (<see cref="PlaceLocator"/>),
/// so a visitor's "Cambridge" means what an advert's "Cambridge" means. Where an advert's name would stay unplaced
/// (two towns of the name, or only villages), a visitor gets choices instead, each labelled "Name, Area".
/// <para>
/// Every label given out resolves back to the same point: a bare name goes through the same rules again, and
/// "Name, Area" picks the place of exactly that name in that area.
/// </para>
/// </summary>
public static class VisitorPlaces
{
    private static readonly Dictionary<string, int> Ranks = new(StringComparer.OrdinalIgnoreCase)
    {
        ["City"] = 0, ["Town"] = 1, ["Village"] = 2, ["Suburban Area"] = 3, ["Other Settlement"] = 3, ["Hamlet"] = 4,
    };

    /// <summary>A bare name ("Royston") that no correction or stored place answered, decided from the search results.</summary>
    public static VisitorLookup FromSearch(string name, UkDistrict? district, IReadOnlyList<PlaceCandidate> candidates)
    {
        var match = PlaceLocator.Locate(name, correction: null, district, candidates);
        if (match.Point is { } point)
        {
            var label = match.Outcome == PlaceOutcome.District ? district!.Name : LabelFor(name, point, candidates);
            return VisitorLookup.At(new(label, point, IsPostcodeDistrict: false));
        }
        return match.Outcome switch
        {
            PlaceOutcome.TooBroad or PlaceOutcome.DistrictTooLarge => VisitorLookup.TooBroad(name),
            PlaceOutcome.Ambiguous => ChooseOrNotFound(name, Named(name, candidates).Where(c => Rank(c) <= 1).ToList(), onlySmallPlaces: false),
            PlaceOutcome.NeedsReview => ChooseOrNotFound(name, Named(name, candidates).ToList(), onlySmallPlaces: true),
            _ => VisitorLookup.NotFound($"\"{name}\""),
        };
    }

    /// <summary>"Name, Area": the place of exactly that name whose county or district is that area, the largest first.</summary>
    public static VisitorLookup FromSearch(string name, string area, IReadOnlyList<PlaceCandidate> candidates)
    {
        var areaKey = PlaceLocator.DistrictKey(area);
        var found = Named(name, candidates)
            .Where(c => PlaceLocator.DistrictKey(c.County) == areaKey || PlaceLocator.DistrictKey(c.District) == areaKey
                        || PlaceLocator.DistrictKey(c.Country) == areaKey)
            .OrderBy(c => PlaceLocator.DistrictKey(AreaOf(c)) == areaKey ? 0 : 1)   // as its label names it, first
            .ThenBy(Rank)
            .FirstOrDefault();
        return found is null
            ? VisitorLookup.NotFound($"\"{name}, {area}\"")
            : VisitorLookup.At(new(PlaceLocator.DistrictKey(found.Country) == areaKey && PlaceLocator.DistrictKey(AreaOf(found)) != areaKey
                ? $"{NameAsTyped(name, found)}, {found.Country}" : Label(name, found), found.Point, IsPostcodeDistrict: false));
    }

    /// <summary>
    /// The label for the place at <paramref name="point"/> that a bare name was answered with (#70): the name alone, or,
    /// when another town or city shares it, "Name, Area" with the most natural area that still leads back to this place:
    /// the country for Wales, Scotland and Northern Ireland ("Newport, Wales"), otherwise its county or district.
    /// </summary>
    public static string LabelFor(string typed, GeoPoint point, IReadOnlyList<PlaceCandidate> candidates)
    {
        var named = Named(typed, candidates).ToList();
        if (named.FirstOrDefault(c => c.Point == point) is not { } place) return typed;
        var name = NameAsTyped(typed, place);
        if (!named.Any(c => c.Point != point && Rank(c) <= 1)) return name;
        var areas = new[] { place.Country is { } country && !country.Equals("England", StringComparison.OrdinalIgnoreCase) ? country : null, AreaOf(place) };
        foreach (var area in areas.OfType<string>())
            if (FromSearch(typed, area, candidates) is { Location: { } back } && back.Point == point) return back.Label;
        return name;
    }

    /// <summary>
    /// A place's label for choices and links ("Newport, Isle of Wight"), under the name the visitor used: the city
    /// recorded as "Casnewydd" (also "Newport") is labelled "Newport, …" for a visitor who typed "Newport".
    /// </summary>
    public static string Label(string typed, PlaceCandidate place) => $"{NameAsTyped(typed, place)}, {AreaOf(place)}";

    private static string NameAsTyped(string typed, PlaceCandidate place) =>
        place.OtherName is { } other && PlaceLocator.Key(place.Name) != PlaceLocator.Key(typed) && PlaceLocator.Key(other) == PlaceLocator.Key(typed)
            ? other : place.Name;

    private static string? AreaOf(PlaceCandidate place) => place.County ?? place.District;

    private static IEnumerable<PlaceCandidate> Named(string name, IReadOnlyList<PlaceCandidate> candidates)
    {
        var key = PlaceLocator.Key(name);
        return candidates.Where(c => PlaceLocator.Key(c.Name) == key || (c.OtherName is { } other && PlaceLocator.Key(other) == key));
    }

    private static int Rank(PlaceCandidate place) => Ranks.GetValueOrDefault(place.Type, 3);

    private static VisitorLookup ChooseOrNotFound(string name, IReadOnlyList<PlaceCandidate> places, bool onlySmallPlaces)
    {
        // A label two places would share can't lead back to one of them, so neither is offered.
        var choices = places.Where(p => AreaOf(p) is not null).OrderBy(Rank)
            .GroupBy(p => Label(name, p)).Where(g => g.Count() == 1).Select(g => g.Key)
            .Take(VisitorLookup.MaxChoices).ToList();
        return choices.Count > 0 ? VisitorLookup.Choose(name, choices, onlySmallPlaces) : VisitorLookup.NotFound($"\"{name}\"");
    }
}
