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
    int? SalaryRoles,
    decimal? SalaryP25,
    decimal? SalaryP75,
    int? DayRateRoles,
    decimal? DayRateP25,
    decimal? DayRateMedian,
    decimal? DayRateP75,
    IReadOnlyDictionary<string, int> Skills)
{
    public static MarketDayDto From(MarketDay d) => new(
        d.Day, d.Category, d.RecordedAt, d.Backfilled, d.LiveAdverts, d.LiveRoles, d.NewRoles, d.RepostedRoles,
        d.MultiAgencyRoles, d.DuplicateShare, d.AgencyShare, d.HiddenSalaryShare, d.MedianSalary,
        d.SalaryRoles, d.SalaryP25, d.SalaryP75, d.DayRateRoles, d.DayRateP25, d.DayRateMedian, d.DayRateP75, d.Skills);
}
