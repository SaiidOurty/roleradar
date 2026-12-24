using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// #165 (Feature 4): adverts Reed has closed leave the live list. Three shortlisted roles were still listed after Reed's
/// pages said "This job has expired", because Reed's search kept returning them.
/// </summary>
public class AdvertClosureTests
{
    private static JobListing Seen(int hoursAgo, DateTimeOffset? expires = null, DateTimeOffset? closed = null)
    {
        var l = Listing(".NET Developer");
        l.LastSeenAt = Now.AddHours(-hoursAgo);
        l.ExpiresAt = expires;
        l.ClosedAt = closed;
        return l;
    }

    private static MarketSnapshot Snapshot(params JobListing[] listings) =>
        MarketAnalyzer.Analyze(listings, Now) with { LiveSince = Now.AddDays(-3) };

    [Fact]
    public void An_advert_is_closed_once_reed_says_so_or_its_closing_date_has_passed()
    {
        var today = new DateTimeOffset(Now.Date, TimeSpan.Zero);

        Assert.False(AdvertClosure.IsClosed(Seen(1), Now));
        Assert.True(AdvertClosure.IsClosed(Seen(1, closed: Now.AddHours(-2)), Now));
        Assert.True(AdvertClosure.IsClosed(Seen(1, expires: today.AddDays(-1)), Now));   // closed yesterday
        Assert.False(AdvertClosure.IsClosed(Seen(1, expires: today), Now));               // its last day is today
        Assert.False(AdvertClosure.IsClosed(Seen(1, expires: today.AddDays(20)), Now));
    }

    [Fact]
    public void A_role_whose_adverts_are_all_closed_isnt_live_even_if_reeds_search_still_returns_it()
    {
        var snapshot = Snapshot(Seen(2, closed: Now.AddHours(-1)));

        Assert.Empty(snapshot.LiveRoles);
        Assert.Single(snapshot.Roles);   // its history and page are kept
    }

    [Fact]
    public void The_role_page_and_applied_list_say_the_advert_closed_rather_than_when_it_was_last_seen()
    {
        static string Ago(DateTimeOffset when) => "2 hours ago";

        var closed = Snapshot(Seen(2, closed: Now.AddHours(-1)));
        var open = Snapshot(Seen(2));
        var gone = Snapshot(Seen(24 * 5));   // out of the live window: not closed, just not seen

        Assert.Equal("Advert closed", closed.AdvertisedText(closed.Roles[0].Cluster, Ago));
        Assert.Equal("Still advertised", open.AdvertisedText(open.Roles[0].Cluster, Ago));
        Assert.Equal("Last seen 2 hours ago", gone.AdvertisedText(gone.Roles[0].Cluster, Ago));
        Assert.False(gone.IsClosed(gone.Roles[0].Cluster));
    }

    [Fact]
    public void A_role_with_one_open_advert_stays_live()
    {
        var closed = Seen(2, closed: Now.AddHours(-1));
        var open = Seen(2);
        open.Company = "Other Recruitment";

        var snapshot = MarketAnalyzer.Analyze([closed, open], Now) with { LiveSince = Now.AddDays(-3) };

        Assert.Single(snapshot.Roles);
        Assert.Single(snapshot.LiveRoles);
    }

    [Fact]
    public void Reading_no_job_marks_the_advert_closed_and_reading_one_again_reopens_it()
    {
        var listing = Seen(30);

        AdvertText.Apply(listing, null, Now);
        Assert.Equal(Now, listing.ClosedAt);

        AdvertText.Apply(listing, null, Now.AddHours(6));
        Assert.Equal(Now, listing.ClosedAt);   // when it first closed

        AdvertText.Apply(listing, new AdvertDetails(null, null, null, null, "Still hiring."), Now.AddDays(1));
        Assert.Null(listing.ClosedAt);
    }

    [Fact]
    public void The_daily_history_doesnt_count_adverts_closed_by_that_day()
    {
        var day = DateOnly.FromDateTime(Now.UtcDateTime);
        var open = Seen(2);
        var closed = Seen(2, expires: new DateTimeOffset(Now.Date, TimeSpan.Zero).AddDays(-1));
        closed.Company = "Other Recruitment";
        closed.Title = "Software Tester";

        var whole = MarketHistory.Measure([open, closed], day, 3, Now, backfilled: false).Single(d => d.Category == MarketDay.AllCategories);

        Assert.Equal(1, whole.LiveAdverts);
    }
}
