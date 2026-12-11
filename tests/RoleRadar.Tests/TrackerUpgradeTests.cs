using System.Text.Json;
using RoleRadar.Core;
using RoleRadar.Web.Components.Shared;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class TrackerUpgradeTests
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now.UtcDateTime);

    [Fact]
    public void A_new_application_gets_a_follow_up_a_week_later()
    {
        var applied = Applications.Record(Cluster(Listing()), "Hays", Now);

        Assert.Equal(Today.AddDays(Applications.FollowUpAfterDays), applied.FollowUpOn);
        Assert.False(Applications.FollowUpDue(applied, Today));
        Assert.True(Applications.FollowUpDue(applied, Today.AddDays(7)));
        Assert.False(Applications.FollowUpDue(Applications.FollowUp(applied, null), Today.AddDays(30)));
    }

    [Fact]
    public void Lists_saved_before_follow_ups_still_load_and_import()
    {
        const string old = """[{"key":"reed-1","title":"Senior .NET Developer","adverts":["Reed:1"],"via":null,"appliedAt":"2026-12-01T10:00:00+00:00"}]""";
        var loaded = JsonSerializer.Deserialize<List<AppliedRole>>(old, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Null(Assert.Single(loaded).FollowUpOn);

        var file = AppliedListFile.Serialize([Applications.FollowUp(loaded[0], new DateOnly(2026, 12, 18))], Now);
        Assert.Equal(new DateOnly(2026, 12, 18), Assert.Single(AppliedListFile.Parse(file).Applications).FollowUpOn);
    }

    [Fact]
    public void Importing_fills_a_missing_follow_up_but_keeps_one_already_set()
    {
        var mine = new AppliedRole("k", "Role", ["Reed:1"], null, Now, new DateOnly(2026, 12, 20));
        var theirs = mine with { FollowUpOn = new DateOnly(2026, 12, 25) };

        Assert.Equal(new DateOnly(2026, 12, 20), Assert.Single(Applications.Merge([mine], [theirs]).Applications).FollowUpOn);
        var filled = Applications.Merge([mine with { FollowUpOn = null }], [theirs]);
        Assert.Equal(1, filled.Updated);
        Assert.Equal(new DateOnly(2026, 12, 25), filled.Applications[0].FollowUpOn);
    }

    [Fact]
    public void The_message_for_other_agencies_names_who_put_you_forward_and_when()
    {
        var applied = new AppliedRole("k", "Senior .NET Developer", [], "Hays", new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.Zero));

        var message = RepresentedNote.Message(applied);

        Assert.Contains("Senior .NET Developer", message);
        Assert.Contains("put forward for it by Hays on 3 December 2026", message);
        Assert.Contains("don't submit my CV", message);
    }

    [Fact]
    public void Applying_directly_or_without_a_note_says_so() =>
        Assert.All([null, "the employer directly"], via =>
            Assert.Contains("applied for it directly", RepresentedNote.Message(new AppliedRole("k", "Role", [], via, Now))));
}
