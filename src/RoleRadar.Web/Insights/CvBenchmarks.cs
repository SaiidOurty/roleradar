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

    /// <summary>A level from a link or form ("junior", "mid", "senior", "lead"); null for any level, false when it isn't one.</summary>
    public static (Seniority? Level, bool Ok) ParseLevel(string? text) =>
        string.IsNullOrWhiteSpace(text) ? (null, true)
        : Enum.TryParse<Seniority>(text.Trim(), ignoreCase: true, out var s) && s != Seniority.Unknown && !int.TryParse(text, out _) ? (s, true)
        : (null, false);
}
