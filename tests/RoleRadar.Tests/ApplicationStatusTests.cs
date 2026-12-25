using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>F4.1 (#205): an application's journey (Interested to Offer or Rejected), its dated history and notes, in Core.</summary>
public class ApplicationStatusTests
{
    private static RoleCluster Role(string key = "reed-1") => new() { Key = key, Listings = [Listing(title: "Developer", company: "Acme")] };

    private static readonly DateOnly Today = DateOnly.FromDateTime(Now.UtcDateTime);

    [Fact]
    public void An_application_saved_before_statuses_existed_reads_as_applied_with_one_dated_step()
    {
        var old = new AppliedRole("reed-1", "Developer", ["reed:1"], "Hays", Now.AddDays(-5));   // no status, history or notes

        Assert.Equal(ApplicationStatus.Applied, Applications.StatusOf(old));
        Assert.Equal([new StatusChange(ApplicationStatus.Applied, Now.AddDays(-5))], Applications.HistoryOf(old));
        Assert.True(Applications.IsActive(old));
    }

    [Fact]
    public void Interested_saves_a_role_without_applying_or_a_follow_up()
    {
        var saved = Applications.Interested(Role(), Now);

        Assert.Equal(ApplicationStatus.Interested, Applications.StatusOf(saved));
        Assert.Null(saved.FollowUpOn);
        Assert.False(Applications.HasApplied(saved));
        Assert.True(Applications.HasApplied(Applications.Record(Role(), null, Now)));
    }

    [Fact]
    public void Each_status_change_is_kept_with_its_date()
    {
        var a = Applications.Interested(Role(), Now.AddDays(-10));
        a = Applications.Move(a, ApplicationStatus.Applied, Now.AddDays(-8));
        a = Applications.Move(a, ApplicationStatus.Interview, Now.AddDays(-2));

        Assert.Equal(ApplicationStatus.Interview, Applications.StatusOf(a));
        Assert.Equal(
            [(ApplicationStatus.Interested, Now.AddDays(-10)), (ApplicationStatus.Applied, Now.AddDays(-8)), (ApplicationStatus.Interview, Now.AddDays(-2))],
            Applications.HistoryOf(a).Select(s => (s.Status, s.At)));
    }

    [Fact]
    public void Applying_after_interest_dates_the_application_then_and_suggests_a_follow_up()
    {
        var a = Applications.Move(Applications.Interested(Role(), Now.AddDays(-10)), ApplicationStatus.Applied, Now);

        Assert.Equal(Now, a.AppliedAt);
        Assert.Equal(Today.AddDays(Applications.FollowUpAfterDays), a.FollowUpOn);
    }

    [Fact]
    public void Moving_to_the_status_it_already_has_changes_nothing()
    {
        var a = Applications.Record(Role(), null, Now.AddDays(-1));
        Assert.Same(a, Applications.Move(a, ApplicationStatus.Applied, Now));
    }

    [Theory]
    [InlineData(ApplicationStatus.Offer)]
    [InlineData(ApplicationStatus.Rejected)]
    public void An_offer_or_a_rejection_closes_the_application_and_its_follow_up(ApplicationStatus end)
    {
        var a = Applications.Move(Applications.Record(Role(), null, Now.AddDays(-10)), end, Now);

        Assert.False(Applications.IsActive(a));
        Assert.Null(a.FollowUpOn);
        Assert.False(Applications.FollowUpDue(a, Today.AddDays(30)));
    }

    [Fact]
    public void Notes_are_trimmed_cut_to_length_and_cleared_when_empty()
    {
        var a = Applications.Record(Role(), null, Now);

        Assert.Equal("Call Sam on Monday", Applications.Note(a, "  Call Sam on Monday \n").Notes);
        Assert.Equal(Applications.MaxNoteLength, Applications.Note(a, new string('x', 5_000)).Notes!.Length);
        Assert.Null(Applications.Note(a, "   ").Notes);
    }

    [Fact]
    public void The_overview_counts_by_status_in_journey_order_and_lists_follow_ups_due()
    {
        var due = Applications.Record(Role("reed-1"), null, Now.AddDays(-9));                      // follow-up 2 days ago
        var notYet = Applications.Record(Role("reed-2"), null, Now);
        var interview = Applications.Move(Applications.Record(Role("reed-3"), null, Now.AddDays(-20)), ApplicationStatus.Interview, Now.AddDays(-1));
        var rejected = Applications.Move(Applications.Record(Role("reed-4"), null, Now.AddDays(-30)), ApplicationStatus.Rejected, Now);
        var interested = Applications.Interested(Role("reed-5"), Now);

        var overview = Applications.Overview([due, notYet, interview, rejected, interested], Today);

        Assert.Equal(
            [(ApplicationStatus.Interested, 1), (ApplicationStatus.Applied, 2), (ApplicationStatus.Interview, 1), (ApplicationStatus.Offer, 0), (ApplicationStatus.Rejected, 1)],
            overview.ByStatus.Select(s => (s.Status, s.Count)));
        Assert.Equal(["reed-1", "reed-3"], overview.FollowUpsDue.Select(a => a.Key).Order());   // interview's own follow-up is from applying
        Assert.Equal(4, overview.Active);
    }

    [Fact]
    public void Importing_keeps_the_latest_status_every_dated_step_and_the_note_already_here()
    {
        var here = Applications.Note(Applications.Record(Role(), null, Now.AddDays(-10)), "my note");
        var there = Applications.Note(Applications.Move(Applications.Record(Role(), null, Now.AddDays(-10)), ApplicationStatus.Interview, Now.AddDays(-1)), "other note");

        var merge = Applications.Merge([here], [there]);

        var combined = Assert.Single(merge.Applications);
        Assert.Equal(1, merge.Updated);
        Assert.Equal(ApplicationStatus.Interview, Applications.StatusOf(combined));
        Assert.Equal([ApplicationStatus.Applied, ApplicationStatus.Interview], Applications.HistoryOf(combined).Select(s => s.Status));
        Assert.Equal("my note", combined.Notes);
        Assert.Equal(0, Applications.Merge(merge.Applications, [there]).Updated);   // twice changes nothing
    }

    [Fact]
    public void Statuses_history_and_notes_survive_the_export_file_and_old_files_still_import()
    {
        var a = Applications.Note(Applications.Move(Applications.Interested(Role(), Now.AddDays(-3)), ApplicationStatus.Applied, Now), "note");

        var read = AppliedListFile.Parse(AppliedListFile.Serialize([a], Now));

        var back = Assert.Single(read.Applications);
        Assert.Equal(ApplicationStatus.Applied, back.Status);
        Assert.Equal(Applications.HistoryOf(a), Applications.HistoryOf(back));
        Assert.Equal("note", back.Notes);
        Assert.Contains("\"status\": \"applied\"", AppliedListFile.Serialize([a], Now));   // readable in the file

        var old = AppliedListFile.Parse("""{"format":"roleradar.applied","version":1,"exportedAt":"2026-12-01T00:00:00Z","applications":[{"key":"reed-9","title":"Tester","adverts":["reed:9"],"appliedAt":"2026-11-30T09:00:00Z"}]}""");
        Assert.Null(old.Error);
        Assert.Equal(ApplicationStatus.Applied, Applications.StatusOf(Assert.Single(old.Applications)));
    }

    [Fact]
    public void An_edited_file_has_its_history_and_notes_cut_down_and_an_unknown_status_read_as_applied()
    {
        var steps = Enumerable.Range(0, 500).Select(i => $$"""{"status":"interview","at":"2026-11-{{1 + i % 28:00}}T09:00:00Z"}""");
        var json = $$"""{"format":"roleradar.applied","version":2,"exportedAt":"2026-12-01T00:00:00Z","applications":[{"key":"reed-9","title":"Tester","adverts":[],"appliedAt":"2026-11-30T09:00:00Z","status":"hired","notes":"{{new string('x', 9_000)}}","history":[{{string.Join(",", steps)}}]}]}""";

        var read = AppliedListFile.Parse(json);

        Assert.Null(read.Error);
        var a = Assert.Single(read.Applications);
        Assert.Equal(ApplicationStatus.Applied, Applications.StatusOf(a));
        Assert.True(a.History!.Count <= Applications.MaxHistory);
        Assert.Equal(Applications.MaxNoteLength, a.Notes!.Length);
    }
}
