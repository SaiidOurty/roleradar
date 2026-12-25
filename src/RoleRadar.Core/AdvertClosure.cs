namespace RoleRadar.Core;

/// <summary>
/// Whether an advert is closed (#165). Reed's search keeps returning some adverts after their pages say "This job has
/// expired", so being seen in a search isn't enough: an advert is closed once Reed's details call has no job for it
/// (<see cref="JobListing.ClosedAt"/>), or once the closing date Reed gives has passed.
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
}
