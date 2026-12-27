namespace RoleRadar.Core;

/// <summary>
/// What the market asks for one target (round 3, CV4): the essential skills most often asked for in live roles of a
/// category, level and area, counted over the roles whose adverts have been read for skills, on a date.
/// <see cref="Skills"/> is empty when fewer than <see cref="CvMarket.MinRoles"/> roles were read: too few to say.
/// </summary>
public sealed record CvBenchmark(string? Category, Seniority? Level, int LiveRoles, int RolesRead, IReadOnlyList<CvBenchmarkSkill> Skills, DateOnly AsOf)
{
    public bool Enough => RolesRead >= CvMarket.MinRoles;
}
