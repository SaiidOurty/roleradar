using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class AdvertDateTests
{
    [Fact]
    public void An_advert_dates_from_the_job_boards_posting_when_that_is_earlier()
    {
        var found = Listing(firstSeenDaysAgo: 0);
        found.PostedAt = Now.AddDays(-24);
        Assert.Equal(Now.AddDays(-24), found.AdvertisedFrom);
    }

    [Fact]
    public void A_posting_date_after_the_first_sighting_is_ignored()
    {
        // Boards re-date reposts; Ping saw the advert before that.
        var seen = Listing(firstSeenDaysAgo: 10);
        seen.PostedAt = Now.AddDays(-2);
        Assert.Equal(Now.AddDays(-10), seen.AdvertisedFrom);
    }

    [Fact]
    public void A_role_found_today_but_posted_weeks_ago_is_not_fresh()
    {
        var late = Listing(company: "Telespazio", poster: PosterType.DirectEmployer, firstSeenDaysAgo: 0);
        late.PostedAt = Now.AddDays(-24);
        var role = new RoleCluster { Key = "k", Listings = [late] };

        Assert.Equal(Now.AddDays(-24), role.FirstAdvertisedAt);
        var signal = SignalScorer.Score(role, Now);
        Assert.DoesNotContain(signal.Flags, f => f.Code == "fresh");
    }

    [Fact]
    public void The_timeline_and_the_role_agree_on_the_first_advert()
    {
        var early = Listing(company: "Hackajob", firstSeenDaysAgo: 0);
        early.PostedAt = Now.AddDays(-24);
        var role = new RoleCluster { Key = "k", Listings = [Listing(company: "Telespazio", firstSeenDaysAgo: 1), early] };
        Assert.Equal(role.FirstAdvertisedAt, Insights.Timeline(role)[0].At);
    }
}
