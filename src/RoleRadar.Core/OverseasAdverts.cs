namespace RoleRadar.Core;

/// <summary>
/// Finds adverts for jobs outside the UK, which our Reed searches return because they pass no location (#83). They stay
/// stored but are left out of the analysis: roles, statistics, history and near-me.
/// <para>An advert is overseas when a part of its location names a country other than the UK ("Zurich, Switzerland",
/// "USA") or a reviewed overseas place (<see cref="OverseasPlace"/>). A reviewed name that is also a UK place
/// ("Newington") counts only with backing: the advert's title names a country or an overseas-only place, or the same
/// advertiser's adverts for the same title include an overseas one. A title alone never moves an advert placed in the
/// UK ("London/Dubai" stays), and an overseas advert leaves its role without taking the role's UK adverts with it.</para>
/// </summary>
public sealed class OverseasAdverts(IReadOnlyCollection<OverseasPlace> places)
{
    /// <summary>
    /// Countries and their usual short forms, as job boards write them (lower case, <see cref="PlaceLocator.Key"/>).
    /// Names that are also UK places ("Holland", "Victoria", "Georgia") are left out.
    /// </summary>
    private static readonly HashSet<string> Countries = new(StringComparer.Ordinal)
    {
        "ireland", "republic of ireland", "eire", "switzerland", "usa", "us", "united states", "united states of america",
        "canada", "australia", "new zealand", "france", "germany", "netherlands", "the netherlands", "belgium",
        "luxembourg", "spain", "portugal", "italy", "greece", "malta", "cyprus", "poland", "czech republic", "czechia",
        "austria", "hungary", "romania", "bulgaria", "croatia", "sweden", "norway", "denmark", "finland", "iceland",
        "estonia", "latvia", "lithuania", "india", "pakistan", "singapore", "hong kong", "china", "japan", "malaysia",
        "philippines", "united arab emirates", "uae", "saudi arabia", "qatar", "south africa", "nigeria", "kenya", "israel",
        "brazil", "mexico",
    };

    private readonly Dictionary<string, OverseasPlace> _places = places.ToDictionary(p => PlaceLocator.Key(p.Name));

    public IReadOnlyCollection<OverseasPlace> Places { get; } = places;

    /// <summary>The adverts in the UK, and those overseas, in their original order.</summary>
    public OverseasSplit Split(IReadOnlyList<JobListing> listings)
    {
        var definite = listings.Where(l => Parts(l.Location).Any(IsAbroad)).ToHashSet();
        // The same advertiser's adverts for the same job: one placed abroad backs its others with names also in the UK.
        var abroadJobs = definite.Select(JobKey).ToHashSet();

        bool Overseas(JobListing l) => definite.Contains(l)
            || (Parts(l.Location).Any(IsAlsoUk) && (TitleNamesAbroad(l.Title) || abroadJobs.Contains(JobKey(l))));

        var overseas = listings.Where(Overseas).ToList();
        var abroad = overseas.ToHashSet();
        return new(listings.Where(l => !abroad.Contains(l)).ToList(), overseas);
    }

    private bool IsAbroad(string part) => Countries.Contains(part) || _places.GetValueOrDefault(part) is { AlsoUk: false };

    private bool IsAlsoUk(string part) => _places.GetValueOrDefault(part) is { AlsoUk: true };

    /// <summary>The title names a country or an overseas-only place as whole words ("Engineer – Sydney").</summary>
    private bool TitleNamesAbroad(string? title)
    {
        var words = $" {PlaceLocator.Key(title)} ".Replace(" northern ireland ", " ", StringComparison.Ordinal);   // the UK, not Ireland
        return Countries.Concat(_places.Where(p => !p.Value.AlsoUk).Select(p => p.Key))
            .Any(name => name.Length > 2 && words.Contains($" {name} ", StringComparison.Ordinal));
    }

    private static (string, string) JobKey(JobListing l) => (Text.PosterKey(l.Company), PlaceLocator.Key(l.Title));

    /// <summary>Each comma-separated part of a location, in <see cref="PlaceLocator.Key"/> form.</summary>
    private static IEnumerable<string> Parts(string? location) =>
        (location ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(PlaceLocator.Key);
}

/// <summary>Adverts split by <see cref="OverseasAdverts.Split"/>: <paramref name="Uk"/> are analysed, <paramref name="Overseas"/> left out.</summary>
public sealed record OverseasSplit(IReadOnlyList<JobListing> Uk, IReadOnlyList<JobListing> Overseas);
