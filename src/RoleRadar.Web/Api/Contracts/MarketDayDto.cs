using RoleRadar.Core;

namespace RoleRadar.Web.Api.Contracts;

/// <summary>One day of the market as /api/history returns it. Separate from the stored <see cref="MarketDay"/>, so a change to the database never changes the API by accident.</summary>
public sealed record MarketDayDto(
    DateOnly Day,
    string Category,
    DateTimeOffset RecordedAt,
    bool Backfilled,
    int LiveAdverts,
    int LiveRoles,
    int NewRoles,
    int RepostedRoles,
    int MultiAgencyRoles,
    double DuplicateShare,
    double AgencyShare,
    double HiddenSalaryShare,
    decimal? MedianSalary,
    IReadOnlyDictionary<string, int> Skills)
{
    public static MarketDayDto From(MarketDay d) => new(
        d.Day, d.Category, d.RecordedAt, d.Backfilled, d.LiveAdverts, d.LiveRoles, d.NewRoles, d.RepostedRoles,
        d.MultiAgencyRoles, d.DuplicateShare, d.AgencyShare, d.HiddenSalaryShare, d.MedianSalary, d.Skills);
}
