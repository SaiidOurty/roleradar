using RoleRadar.Core;

namespace RoleRadar.Web.Api.Contracts;

/// <summary>
/// Salary shown for a role (<see cref="SalaryFigure"/>): the advertised range, or an estimate from similar roles.
/// <paramref name="Basis"/> is "advertised", "inferred" (the advert doesn't say what it's per) or "estimated";
/// <paramref name="Period"/> is "year", "day" or "hour". <paramref name="Estimated"/> stays for existing clients.
/// </summary>
public sealed record SalaryBand(decimal Min, decimal Max, bool Estimated, string Basis, string Period)
{
    public static SalaryBand? From(RoleView role) => SalaryFigure.Of(role) is { } f
        ? new(f.Min, f.Max, f.Basis == PayBasis.Estimated, f.BasisName, f.PeriodName)
        : null;
}

/// <summary>
/// The skills a role's adverts call essential and those they call nice to have (#162), read from the full advert text.
/// Both empty when its adverts haven't been read for skills yet or name none.
/// </summary>
public sealed record RoleSkillsDto(IReadOnlyList<string> Essential, IReadOnlyList<string> NiceToHave)
{
    public static RoleSkillsDto From(RoleSkills skills) => new(skills.Essential, skills.NiceToHave);
}

/// <summary>
/// Where the role's work mode, seniority and skills came from (fix prompt round 2): "listing" (title, place or search
/// snippet), "advert" (rules reading the full advert), "unknown" (nothing says, so it isn't guessed); for skills also
/// "none-found" (the advert was read and names no known skill) and "not-read" (no advert read yet).
/// </summary>
public sealed record RoleSourcesDto(string WorkMode, string Seniority, string Skills)
{
    public static RoleSourcesDto From(RoleFactSources s) => new(Name(s.WorkMode), Name(s.Seniority), Name(s.Skills));

    private static string Name(FactSource source) => source switch
    {
        FactSource.Listing => "listing",
        FactSource.Advert => "advert",
        FactSource.NoneFound => "none-found",
        FactSource.NotRead => "not-read",
        _ => "unknown",
    };
}

/// <summary>One de-duplicated role as returned by the public API and feeds.</summary>
/// <param name="Url">The link to the role's advert on its job board (#169); null when no advert has one.</param>
/// <param name="ManyPlaces">One advertiser lists the role in 10 or more places, so it has no distance and is left out of
/// <c>near</c> searches.</param>
/// <param name="TrainingScheme">Likely a paid course rather than a job: a training provider's trainee advert (#167).</param>
/// <param name="Sources">Where <paramref name="WorkMode"/>, <paramref name="Seniority"/> and <paramref name="Skills"/> came from.</param>
/// <param name="Location">"Remote (UK)" for a remote role, otherwise the place its main advert names (<see cref="RoleLocation"/>).</param>
/// <param name="AdvertisedLocation">The place the main advert names, whatever the work mode: for a remote role, usually the
/// agency's city. Added at the end so existing clients are unaffected (fix prompt round 2, PR 7).</param>
/// <param name="Locations">Every place the role is listed under; at most <see cref="ListLocations"/> on the list endpoint.</param>
/// <param name="LocationCount">How many places the role is listed under, also when <paramref name="Locations"/> is cut
/// short (fix prompt round 2, PR 9). Added at the end so existing clients are unaffected.</param>
public sealed record RoleSummary(
    string Id,
    string Title,
    string Category,
    IReadOnlyList<string> Stack,
    string CategoryReason,
    string Location,
    IReadOnlyList<string> Locations,
    string Seniority,
    int Adverts,
    IReadOnlyList<string> Posters,
    int Agencies,
    int Reposts,
    SalaryBand? Salary,
    DateTimeOffset FirstSeen,
    DateTimeOffset LastSeen,
    int Score,
    string Verdict,
    IReadOnlyList<string> Flags,
    bool VisaSponsor,
    string? SponsorshipWording,
    string? VisaPay,
    int? Applications,
    string WorkMode,
    int? OfficeDays,
    bool Contract,
    string Ir35,
    bool ManyPlaces,
    DistanceDto? Distance = null,
    RoleSkillsDto? Skills = null,
    bool TrainingScheme = false,
    string? Url = null,
    RoleSourcesDto? Sources = null,
    string? AdvertisedLocation = null,
    int LocationCount = 0)
{
    /// <summary>Most places a role lists on <c>/api/roles</c>: one role was listed under 117. <c>/api/roles/{id}</c> has them all.</summary>
    public const int ListLocations = 5;

    /// <param name="distance">How far it is from the search's <c>near</c> place, when one was given.</param>
    /// <param name="maxLocations">Most places to list (the list endpoint passes <see cref="ListLocations"/>); null lists all.</param>
    public static RoleSummary From(RoleView r, DistanceDto? distance = null, int? maxLocations = null)
    {
        var c = r.Cluster;
        return new(c.Key, c.Title, c.Category, r.Stack ?? [], CategoryClassifier.Match(c.Representative)?.Reason.ToString() ?? "", RoleLocation.Primary(r), maxLocations is { } max ? c.Locations.Take(max).ToList() : c.Locations, c.Seniority.ToString(), c.Listings.Count,
            c.Posters, c.AgencyPosterCount, c.RepostCount, SalaryBand.From(r), c.FirstAdvertisedAt, c.LastSeenAt,
            r.Signal.Score, r.Signal.Verdict.ToString(), r.Signal.Flags.Select(f => f.Code).ToList(), r.VisaSponsor,
            r.Visa?.Wording.ToString(), r.Visa?.Pay.ToString(), c.Applications?.Total,
            c.Arrangement.Mode.ToString(), c.Arrangement.OfficeDays, c.Arrangement.Contract, c.Arrangement.Ir35.ToString(),
            r.Spread is not null, distance, RoleSkillsDto.From(SkillNeeds.For(c)), r.TrainingScheme, c.AdvertUrl,
            RoleSourcesDto.From(RoleFactSources.For(c)), c.Location, c.Locations.Count);
    }
}
