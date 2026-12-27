using RoleRadar.Core;

namespace RoleRadar.Web.Api.Contracts;

/// <summary>One benchmark skill as /api/cv-benchmark returns it.</summary>
public sealed record CvBenchmarkSkillDto(string Skill, int Roles, double Share);

/// <summary>
/// /api/cv-benchmark: the essential skills most asked for in live roles of a category, level and area. skills is empty
/// when enough is false (fewer than 30 roles read for skills).
/// </summary>
public sealed record CvBenchmarkDto(string? Category, string? Level, int LiveRoles, int RolesRead, bool Enough, DateOnly AsOf, IReadOnlyList<CvBenchmarkSkillDto> Skills)
{
    public static CvBenchmarkDto From(CvBenchmark b) => new(b.Category, b.Level?.ToString().ToLowerInvariant(), b.LiveRoles, b.RolesRead, b.Enough, b.AsOf,
        b.Skills.Select(s => new CvBenchmarkSkillDto(s.Skill, s.Roles, Math.Round(s.Share, 3))).ToList());
}
