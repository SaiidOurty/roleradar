using RoleRadar.Core;

namespace RoleRadar.Web.Api.Contracts;

/// <summary>One advert behind a role, as <c>/api/roles/{id}</c> lists it: who posted it, where, and its link (#169).</summary>
/// <param name="Closed">The job board says the advert has closed, or its closing date has passed.</param>
public sealed record AdvertDto(
    string Source,
    string Advertiser,
    string AdvertiserType,
    string Title,
    string Location,
    string? Url,
    DateTimeOffset FirstSeen,
    DateTimeOffset LastSeen,
    bool Closed)
{
    public static AdvertDto From(JobListing l, DateTimeOffset now) =>
        new(l.Source.ToString(), l.Company, l.PosterType.ToString(), l.Title, l.Location,
            string.IsNullOrWhiteSpace(l.Url) ? null : l.Url, l.AdvertisedFrom, l.LastSeenAt, AdvertClosure.IsClosed(l, now));
}

/// <summary>One role with every advert behind it, oldest first. Advert text isn't included: Role Radar keeps only what it read from it.</summary>
public sealed record RoleDetail(RoleSummary Role, IReadOnlyList<AdvertDto> Adverts)
{
    public static RoleDetail From(RoleView role, DateTimeOffset now) =>
        new(RoleSummary.From(role), role.Cluster.Listings.OrderBy(l => l.AdvertisedFrom).Select(l => AdvertDto.From(l, now)).ToList());
}
