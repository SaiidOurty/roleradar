using RoleRadar.Core;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Web.Components.Shared;

namespace RoleRadar.Web;

/// <summary>
/// The CV benchmark for a target (round 3, CV4), shared by /cv and /api/cv-benchmark: the live roles the filters keep
/// (category and area, as the role list reads them), at a level, from the current snapshot. Never sees a CV.
/// </summary>
public sealed class CvBenchmarks(MarketSnapshotService snapshots, TimeProvider clock)
{
    public async Task<CvBenchmark> ForAsync(RoleQuery query, Seniority? level, CancellationToken ct = default)
    {
        var snapshot = await snapshots.GetAsync(ct);
        var roles = query.Apply(snapshot.LiveRoles, snapshot.PointOf);
        return CvMarket.Benchmark(roles, query.Category, level, UiFormat.UkDate(clock.GetUtcNow()));
    }

    /// <summary>
    /// The live roles (the filters' category and area) that fit a CV best, by the role match (F6) on the skills found in
    /// the CV and the level aimed for: at most <paramref name="take"/>, best first, only those scoring above zero.
    /// </summary>
    public async Task<IReadOnlyList<(RoleView Role, RoleMatch Match)>> BestFitAsync(RoleQuery query, MatchProfile profile, int take, CancellationToken ct = default)
    {
        if (profile.IsEmpty) return [];
        var snapshot = await snapshots.GetAsync(ct);
        return query.Apply(snapshot.LiveRoles, snapshot.PointOf)
            .Select(r => (Role: r, Match: RoleMatching.Of(profile, r, snapshot.PointOf)))
            .Where(x => x.Match is { Score: > 0 })
            .OrderByDescending(x => x.Match!.Score).ThenByDescending(x => x.Role.Signal.Score)
            .Take(take)
            .Select(x => (x.Role, x.Match!))
            .ToList();
    }

    /// <summary>A level from a link or form ("junior", "mid", "senior", "lead"); null for any level, false when it isn't one.</summary>
    public static (Seniority? Level, bool Ok) ParseLevel(string? text) =>
        string.IsNullOrWhiteSpace(text) ? (null, true)
        : Enum.TryParse<Seniority>(text.Trim(), ignoreCase: true, out var s) && s != Seniority.Unknown && !int.TryParse(text, out _) ? (s, true)
        : (null, false);
}
