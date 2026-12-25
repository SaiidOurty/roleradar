using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;

namespace RoleRadar.Infrastructure.Places;

/// <summary>
/// Turns what a visitor typed (a town, a city, a postcode or a postcode district) into a place to measure distances from,
/// or into choices or a message (<see cref="VisitorLookup"/>). Never throws for bad input or a failed service.
/// <para>
/// Answered locally first, in this order, with no outgoing call: the cache of earlier answers; a GB postcode district
/// (<see cref="PostcodeDistricts"/>); a reviewed correction with coordinates; a place already located for the adverts
/// (<c>place_locations</c>); a county or region (too broad). Only then is postcodes.io asked: for a Northern Ireland
/// district, or a name, under the shared <see cref="VisitorCallBudget"/>.
/// </para>
/// <para>
/// Privacy: a full postcode is cut to its district before anything here sees it (<see cref="VisitorPlaceInput"/>), so
/// only the district is ever looked up, cached or logged.
/// </para>
/// <para>
/// Stored places are read in a scope of their own, so a page that keeps this service for a whole visit never shares a
/// database context between lookups.
/// </para>
/// </summary>
public sealed class VisitorLocationService(
    PostcodeDistricts districts,
    PlaceReferenceData reference,
    PlaceSearchClient search,
    PostcodeDistrictClient northernIreland,
    VisitorLookupCache cache,
    VisitorCallBudget budget,
    IServiceScopeFactory scopes,
    ILogger<VisitorLocationService> log,
    VisitorKey? visitor = null)
{
    private readonly string _visitor = (visitor ?? new VisitorKey()).Value;

    /// <summary>Whether the lookup in progress asked postcodes.io; only then is its "not found" remembered.</summary>
    private bool _asked;

    private bool TryCall() => _asked = budget.TryTake(_visitor);

    public async Task<VisitorLookup> ResolveAsync(string? text, CancellationToken ct = default)
    {
        var (input, problem) = VisitorPlaceInput.Parse(text);
        if (input is null) return problem!;

        var key = input.District is { } d ? $"district:{d}" : $"name:{PlaceLocator.Key(input.Name)}|{PlaceLocator.DistrictKey(input.Area)}";
        if (cache.TryGet(key, out var known)) return Result(VisitorLookup.At(known));
        if (cache.TryGetMissing(key, out var missing)) return Result(missing);

        _asked = false;

        var (lookup, keep) = input.District is { } district ? await DistrictAsync(district, ct)
            : input.Area is { } area ? await SearchedAsync(input.Name!, area, ct)
            : await NameAsync(input.Name!, ct);
        if (keep && lookup.Location is { } location) cache.Set(key, location);
        if (keep && _asked && lookup.Status == VisitorLookupStatus.NotFound) cache.SetMissing(key, lookup);
        log.LogDebug("Visitor place lookup ({Kind}): {Status}", input.District is null ? "name" : "postcode district", lookup.Status);
        return Result(lookup);

        VisitorLookup Result(VisitorLookup lookup) => input.WasFullPostcode ? lookup with { WasFullPostcode = true } : lookup;
    }

    private async Task<(VisitorLookup, bool Keep)> DistrictAsync(string district, CancellationToken ct)
    {
        var notFound = VisitorLookup.NotFound($"the {district} area");
        if (!PostcodeDistricts.IsNorthernIreland(district))
            return (districts.CentreOf(district) is { } centre ? VisitorLookup.At(new(district, centre, IsPostcodeDistrict: true)) : notFound, true);

        if (!TryCall()) return (VisitorLookup.Busy, false);
        var (answered, found) = await northernIreland.CentreOfAsync(district, ct);
        return (!answered ? VisitorLookup.Unavailable
            : found is { } point ? VisitorLookup.At(new(district, point, IsPostcodeDistrict: true))
            : notFound, true);
    }

    private async Task<(VisitorLookup, bool Keep)> NameAsync(string name, CancellationToken ct)
    {
        // A correction saying a name has no place was decided about advert text ("Royston" alone): a visitor gets
        // choices for it from the search instead.
        if (reference.CorrectionFor(name) is { Point: { } corrected } correction)
            return (VisitorLookup.At(new(correction.Name, corrected, IsPostcodeDistrict: false)), true);
        if (await StoredAsync(name, ct) is var (stored, sharesName) && stored is not null)
        {
            if (!sharesName) return (stored, true);
            // Other places share the name (#70): a search gives this one its area ("Newport, Wales"). Without one it is
            // answered as stored, and not kept, so the label comes once a search can be made.
            if (!TryCall() || await search.SearchAsync(name, ct) is not { } found) return (stored, false);
            var point = stored.Location!.Point;
            return (VisitorLookup.At(new(VisitorPlaces.LabelFor(name, point, found), point, IsPostcodeDistrict: false)), true);
        }

        var district = reference.DistrictFor(name);
        if (district is null && UkPlace.IsBroadArea(name)) return (VisitorLookup.TooBroad(name), true);

        // A council district can still be answered from its centre when the search can't be made; not kept, so the
        // town of that name inside it is found once the search works again.
        if (!TryCall()) return Unsearched(VisitorLookup.Busy);
        return await search.SearchAsync(name, ct) is { } candidates
            ? (VisitorPlaces.FromSearch(name, district, candidates), true)
            : Unsearched(VisitorLookup.Unavailable);

        (VisitorLookup, bool) Unsearched(VisitorLookup why) =>
            (district is not null && VisitorPlaces.FromSearch(name, district, []) is { Found: true } centre ? centre : why, false);
    }

    private async Task<(VisitorLookup, bool Keep)> SearchedAsync(string name, string area, CancellationToken ct)
    {
        if (!TryCall()) return (VisitorLookup.Busy, false);
        return await search.SearchAsync(name, ct) is { } candidates
            ? (VisitorPlaces.FromSearch(name, area, candidates), true)
            : (VisitorLookup.Unavailable, false);
    }

    /// <summary>A place the adverts already use, located by the advert rules: its stored name and coordinates, and whether other places share the name.</summary>
    private async Task<(VisitorLookup? Lookup, bool SharesName)> StoredAsync(string name, CancellationToken ct)
    {
        var key = PlaceLocator.Key(name);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var stored = await scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>().PlaceLocations.AsNoTracking()
                .Where(p => p.Key == key && p.Latitude != null && p.Longitude != null)
                .Select(p => new { p.Name, p.Latitude, p.Longitude, p.SharesNameWith })
                .FirstOrDefaultAsync(ct);
            return stored is null ? (null, false)
                : (VisitorLookup.At(new(stored.Name, new(stored.Latitude!.Value, stored.Longitude!.Value), IsPostcodeDistrict: false)), stored.SharesNameWith > 0);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            log.LogWarning("Stored places couldn't be read for a visitor lookup: {Message}", ex.Message);
            return (null, false);   // the search can still answer
        }
    }
}
