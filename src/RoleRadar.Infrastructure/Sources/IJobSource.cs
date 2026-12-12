using RoleRadar.Core;

namespace RoleRadar.Infrastructure.Sources;

public interface IJobSource
{
    JobSource Source { get; }
    bool IsConfigured { get; }

    /// <summary>One search. A failed page doesn't throw: the result keeps every page that arrived and says what failed.</summary>
    Task<SearchResult> SearchAsync(string keywords, string? location, CancellationToken ct);
}

/// <summary>What one search found.</summary>
/// <param name="Listings">Every listing from the pages that arrived, even when a later page failed.</param>
/// <param name="Retries">Retries the search's calls needed (see <see cref="RetryHandler"/>).</param>
/// <param name="Error">Why a page failed (a status code, "timed out"...), never a URL or key; null when every page arrived.</param>
public sealed record SearchResult(IReadOnlyList<JobListing> Listings, int Retries = 0, string? Error = null)
{
    public static readonly SearchResult Empty = new([]);

    public bool Complete => Error is null;
}
