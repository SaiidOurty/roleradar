namespace RoleRadar.Core;

/// <summary>How the latest fetch went, in the terms the freshness rule needs.</summary>
public enum LatestFetch
{
    /// <summary>No fetch has been recorded.</summary>
    None,
    /// <summary>Every search worked.</summary>
    Complete,
    /// <summary>Some or all searches failed.</summary>
    Incomplete,
}

/// <summary>Whether the site's data is fresh enough: Ok, Warning (worth a look, no alert) or Failing (alert).</summary>
public enum FreshnessLevel { Ok, Warning, Failing }

/// <summary>Why the data has the freshness it has.</summary>
public enum FreshnessReason
{
    /// <summary>No job board is configured: the site serves demo data and never fetches.</summary>
    NoSourceConfigured,
    /// <summary>No fetch has been recorded yet, and the app started less than one stale period ago.</summary>
    WaitingForFirstFetch,
    /// <summary>
    /// Within the first stale period, fetches have run but none has brought data: the first one failed. Worth a look
    /// (a wrong API key looks like this), but not yet an alert.
    /// </summary>
    FirstFetchFailed,
    /// <summary>No fetch has brought data since the app started, more than one stale period ago.</summary>
    NoDataSinceStart,
    /// <summary>The last data is older than the stale period.</summary>
    Stale,
    /// <summary>The data is fresh, but the latest fetch was partial or failed.</summary>
    LatestFetchIncomplete,
    /// <summary>The data is fresh and the latest fetch was complete.</summary>
    Fresh,
}

/// <summary>The verdict on data freshness, with the figures it was based on.</summary>
/// <param name="PollEvery">How often new data should arrive.</param>
/// <param name="SinceStart">How long the app has been running.</param>
/// <param name="Age">How old the last data is; null when no fetch has brought any.</param>
public sealed record Freshness(FreshnessReason Reason, TimeSpan PollEvery, TimeSpan SinceStart, TimeSpan? Age)
{
    public TimeSpan StaleAfter => DataFreshness.StaleAfter(PollEvery);

    public FreshnessLevel Level => Reason switch
    {
        FreshnessReason.Stale or FreshnessReason.NoDataSinceStart => FreshnessLevel.Failing,
        FreshnessReason.LatestFetchIncomplete or FreshnessReason.FirstFetchFailed => FreshnessLevel.Warning,
        _ => FreshnessLevel.Ok,
    };
}

/// <summary>
/// Is the site still getting new data? Data goes stale after two polling intervals plus an hour: one missed poll is
/// fine, two in a row are not. A fetch that brought data is any partial or complete one, whatever it returned.
/// </summary>
public static class DataFreshness
{
    public static TimeSpan StaleAfter(TimeSpan pollEvery) => 2 * pollEvery + TimeSpan.FromHours(1);

    /// <param name="lastDataAt">When the last fetch that brought data finished; null when none has.</param>
    /// <param name="startedAt">When the app started: the first fetch gets one stale period of grace.</param>
    public static Freshness Assess(bool sourceConfigured, LatestFetch latest, DateTimeOffset? lastDataAt,
        DateTimeOffset startedAt, DateTimeOffset now, TimeSpan pollEvery)
    {
        var staleAfter = StaleAfter(pollEvery);
        var sinceStart = now - startedAt;
        var age = now - lastDataAt;
        var reason = (sourceConfigured, age) switch
        {
            (false, _) => FreshnessReason.NoSourceConfigured,
            (_, null) when sinceStart > staleAfter => FreshnessReason.NoDataSinceStart,
            (_, null) => latest == LatestFetch.None ? FreshnessReason.WaitingForFirstFetch : FreshnessReason.FirstFetchFailed,
            (_, { } a) when a > staleAfter => FreshnessReason.Stale,
            _ when latest != LatestFetch.Complete => FreshnessReason.LatestFetchIncomplete,
            _ => FreshnessReason.Fresh,
        };
        return new Freshness(reason, pollEvery, sinceStart, age);
    }
}
