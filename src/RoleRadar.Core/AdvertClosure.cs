namespace RoleRadar.Core;

/// <summary>What a check of an advert's page on its job board found.</summary>
public enum PageCheck
{
    /// <summary>The page is there: the advert is still up.</summary>
    Open,

    /// <summary>The board says the page doesn't exist (404) or is gone for good (410): the advert is closed.</summary>
    Gone,

    /// <summary>Anything else (a block, a rate limit, a server error, no answer): it says nothing about the advert.</summary>
    NoAnswer,
}

/// <summary>
/// Whether an advert is closed (#165). Reed's search keeps returning some adverts after their pages say "This job has
/// expired", so being seen in a search isn't enough: an advert is closed once Reed's details call has no job for it,
/// once its page on Reed is gone (404 or 410; fix prompt round 2, PR 4) (<see cref="JobListing.ClosedAt"/>), or once
/// the closing date Reed gives has passed. A role is live only while one of its adverts is open
/// (<see cref="MarketSnapshot.IsLive"/>).
/// </summary>
public static class AdvertClosure
{
    /// <summary>
    /// Closed as of <paramref name="now"/>. Reed gives a closing date without a time, so an advert closing today is
    /// open until the end of the day.
    /// </summary>
    public static bool IsClosed(JobListing listing, DateTimeOffset now) =>
        listing.ClosedAt is { } closed && closed <= now
        || listing.ExpiresAt is { } expires && expires.UtcDateTime.Date.AddDays(1) <= now.UtcDateTime;

    /// <summary>What an HTTP status from an advert's page means.</summary>
    public static PageCheck FromStatus(int? status) => status switch
    {
        >= 200 and < 300 => PageCheck.Open,
        404 or 410 => PageCheck.Gone,
        _ => PageCheck.NoAnswer,
    };

    /// <summary>
    /// Records a page check: a gone page closes the advert (from the first time it was found gone); an open or gone page
    /// counts as checked. A check with no answer changes nothing, so the advert is tried again next time.
    /// </summary>
    public static void Record(JobListing listing, PageCheck check, DateTimeOffset now)
    {
        if (check == PageCheck.NoAnswer) return;
        listing.PageCheckedAt = now;
        if (check == PageCheck.Gone) listing.ClosedAt ??= now;
    }
}
