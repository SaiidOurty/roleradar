using RoleRadar.Core;

namespace RoleRadar.Web.Api.Contracts;

/// <summary>Market numbers as /api/stats returns them, kept apart from the analysis's own <see cref="MarketStats"/>.</summary>
public sealed record MarketStatsDto(
    int TotalListings,
    int UniqueRoles,
    double DuplicateShare,
    double AgencyShare,
    double HiddenSalaryShare,
    int RepostedRoles,
    int MultiAgencyRoles)
{
    public static MarketStatsDto From(MarketStats s) => new(
        s.TotalListings, s.UniqueRoles, s.DuplicateShare, s.AgencyShare, s.HiddenSalaryShare, s.RepostedRoles, s.MultiAgencyRoles);
}
