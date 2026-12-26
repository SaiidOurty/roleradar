using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>Round 3, PR 08: people set the day they applied, not just the day they marked it.</summary>
public class AppliedOnTests
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now.UtcDateTime);   // 10 Dec

    [Fact]
    public void Applied_yesterday_and_marked_today_reads_as_yesterday()
    {
        // reed-57682088: applied on 25 Dec, marked on 26 Dec, shown as "today".
        var role = Role(Listing(externalId: "57682088", firstSeenDaysAgo: 5)).Cluster;
        var marked = Applications.Record(role, "Noir", Now);

        var set = Applications.AppliedOn(marked, Today.AddDays(-1), role, Today);

        Assert.Equal(Today.AddDays(-1), DateOnly.FromDateTime(set.AppliedAt.UtcDateTime));
        Assert.Equal(Today.AddDays(-1 + Applications.FollowUpAfterDays), set.FollowUpOn);   // the suggestion moves with it
        Assert.Equal(set.AppliedAt, Assert.Single(Applications.HistoryOf(set), s => s.Status == ApplicationStatus.Applied).At);
    }

    [Fact]
    public void An_advert_posted_between_applying_and_marking_counts_as_new()
    {
        var first = Listing(company: "Noir", firstSeenDaysAgo: 5);
        var later = Listing(company: "Other Agency", firstSeenDaysAgo: 1);
        var role = Role(first, later).Cluster;
        var marked = Applications.Record(role, "Noir", Now);
        Assert.Empty(Applications.Match(role, [marked])!.NewAdverts);   // both known when marked today

        var set = Applications.AppliedOn(marked, Today.AddDays(-3), role, Today);

        Assert.Equal([later], Applications.Match(role, [set])!.NewAdverts);
    }

    [Fact]
    public void A_follow_up_set_by_hand_stays()
    {
        var role = Role(Listing()).Cluster;
        var marked = Applications.FollowUp(Applications.Record(role, null, Now), Today.AddDays(2));

        Assert.Equal(Today.AddDays(2), Applications.AppliedOn(marked, Today.AddDays(-1), role, Today).FollowUpOn);
    }

    [Fact]
    public void A_day_in_the_future_or_an_interested_role_changes_nothing()
    {
        var role = Role(Listing()).Cluster;
        var marked = Applications.Record(role, null, Now);
        var interested = Applications.Interested(role, Now);

        Assert.Same(marked, Applications.AppliedOn(marked, Today.AddDays(1), role, Today));
        Assert.Same(interested, Applications.AppliedOn(interested, Today.AddDays(-1), role, Today));
    }

    [Fact]
    public void A_role_no_longer_tracked_keeps_its_adverts()
    {
        var role = Role(Listing()).Cluster;
        var marked = Applications.Record(role, null, Now);

        Assert.Equal(marked.Adverts, Applications.AppliedOn(marked, Today.AddDays(-2), null, Today).Adverts);
    }

    [Fact]
    public void The_set_day_goes_out_in_the_export_and_comes_back_in_on_import()
    {
        var role = Role(Listing()).Cluster;
        var set = Applications.AppliedOn(Applications.Record(role, null, Now), Today.AddDays(-4), role, Today);

        var read = AppliedListFile.Parse(AppliedListFile.Serialize([set], Now));

        Assert.Equal(set.AppliedAt, Assert.Single(read.Applications).AppliedAt);
    }
}
