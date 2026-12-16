using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>Saved searches (#32): kept in the browser, with "new since your last visit".</summary>
public class SavedSearchTests
{
    private static SavedSearch Search(string id = "s1", string query = "category=all&q=react", DateTimeOffset? at = null) =>
        new(id, "React roles", query, at ?? Now);

    [Fact]
    public void A_first_visit_marks_roles_seen_since_the_search_was_saved()
    {
        var opened = Search(at: Now.AddDays(-2)).Open(Now);

        Assert.Equal(Now.AddDays(-2), opened.NewSince);
        Assert.Equal(Now, opened.LastOpenedAt);
    }

    [Fact]
    public void A_visit_lasts_until_the_search_is_opened_again_more_than_an_hour_later()
    {
        var firstVisit = Search(at: Now.AddDays(-5)).Open(Now.AddDays(-1));
        var sameVisit = firstVisit.Open(Now.AddDays(-1).AddMinutes(50));
        var stillSame = sameVisit.Open(Now.AddDays(-1).AddMinutes(100));   // 50 minutes after the last open
        var nextVisit = stillSame.Open(Now);

        Assert.Equal(Now.AddDays(-5), sameVisit.NewSince);    // the marks stay while you look
        Assert.Equal(Now.AddDays(-5), stillSame.NewSince);
        Assert.Equal(Now.AddDays(-1).AddMinutes(100), nextVisit.NewSince);   // new means since you last looked
        Assert.Equal(SavedSearch.VisitGap, TimeSpan.FromHours(1));
    }

    [Fact]
    public void Away_from_the_search_new_means_first_seen_after_it_was_last_opened()
    {
        Assert.Equal(Now.AddDays(-2), Search(at: Now.AddDays(-2)).UnseenSince);
        Assert.Equal(Now.AddHours(-3), Search(at: Now.AddDays(-2)).Open(Now.AddHours(-3)).UnseenSince);
    }

    [Fact]
    public void A_role_is_new_when_role_radar_first_saw_any_of_its_adverts_after_the_cutoff()
    {
        var fresh = Cluster(Listing(firstSeenDaysAgo: 1));
        var reposted = Cluster(Listing(firstSeenDaysAgo: 10), Listing(firstSeenDaysAgo: 1));   // a repost joins an old role
        var backdated = Listing(firstSeenDaysAgo: 1);
        backdated.PostedAt = Now.AddDays(-20);   // the board says it was posted long ago; we only just saw it

        Assert.Equal(Now.AddDays(-10), reposted.FirstSeenAt);
        Assert.True(SavedSearch.IsNew(fresh, Now.AddDays(-2)));
        Assert.False(SavedSearch.IsNew(reposted, Now.AddDays(-2)));
        Assert.True(SavedSearch.IsNew(Cluster(backdated), Now.AddDays(-2)));
        Assert.False(SavedSearch.IsNew(fresh, Now));
    }

    [Fact]
    public void Searches_are_added_renamed_and_removed_by_id()
    {
        var (list, error) = SavedSearches.Add([], Search("a"));
        Assert.Null(error);
        list = SavedSearches.Rename(list, "a", "  Remote React  ");
        Assert.Equal("Remote React", Assert.Single(list).Name);
        Assert.Equal("Remote React", SavedSearches.Rename(list, "a", "   ").Single().Name);   // a blank name is ignored
        Assert.Equal(SavedSearches.MaxNameLength, SavedSearches.Rename(list, "a", new string('x', 500)).Single().Name.Length);
        Assert.Empty(SavedSearches.Remove(list, "a"));
    }

    [Fact]
    public void The_same_search_is_saved_once_and_there_is_a_limit()
    {
        var (list, _) = SavedSearches.Add([], Search("a"));
        var (same, error) = SavedSearches.Add(list, Search("b"));
        Assert.Same(list, same);
        Assert.Equal("That search is already saved as “React roles”.", error);
        Assert.Equal("a", SavedSearches.Find(list, "category=all&q=react")?.Id);

        var full = Enumerable.Range(0, SavedSearches.MaxSearches).Select(i => Search($"id{i}", $"q=r{i}")).ToList();
        Assert.Equal($"You can save up to {SavedSearches.MaxSearches} searches. Delete one on your searches page first.",
            SavedSearches.Add(full, Search("new", "q=new")).Error);
    }

    [Fact]
    public void Imported_searches_add_new_ones_and_never_replace_or_exceed_the_limit()
    {
        var saved = new List<SavedSearch> { Search("a", "q=react").Open(Now) };
        var imported = new[] { Search("a", "q=other"), Search("x", "q=react"), Search("y", "q=java"), Search("z", "q=go") };

        var merge = SavedSearches.Merge(saved, imported);

        Assert.Equal(["a", "y", "z"], merge.Searches.Select(s => s.Id));   // same id or same search: kept as saved
        Assert.Equal(Now, merge.Searches[0].LastOpenedAt);
        Assert.Equal(2, merge.Added);

        var full = Enumerable.Range(0, SavedSearches.MaxSearches).Select(i => Search($"id{i}", $"q=r{i}")).ToList();
        Assert.Equal(0, SavedSearches.Merge(full, imported).Added);
    }

    [Fact]
    public void Searches_travel_in_the_applications_file_and_old_files_still_import()
    {
        var searches = new[] { Search("a").Open(Now) };

        var read = AppliedListFile.Parse(AppliedListFile.Serialize([], Now, searches));
        var old = AppliedListFile.Parse("""{"format":"roleradar.applied","version":1,"exportedAt":"2026-12-01T00:00:00Z","applications":[]}""");

        Assert.Null(read.Error);
        Assert.Equal(searches, read.Searches);
        Assert.Null(old.Error);
        Assert.Empty(old.Searches);
    }

    [Fact]
    public void Imported_searches_are_cleaned_rather_than_trusted()
    {
        var json = $$"""
            {"format":"roleradar.applied","version":1,"applications":[],"searches":[
              null,
              {"id":"","name":"No id","query":"q=a","createdAt":"2026-12-01T00:00:00Z"},
              {"id":"b","name":"","query":"q=b","createdAt":"2026-12-01T00:00:00Z"},
              {"id":"c","name":"No query","query":"","createdAt":"2026-12-01T00:00:00Z"},
              {"id":"d","name":"{{new string('n', 500)}}","query":"q={{new string('q', 5000)}}","createdAt":"2026-12-01T00:00:00Z"},
              {"id":"e","name":"Good","query":"q=e","createdAt":"2026-12-01T00:00:00Z"}
            ]}
            """;

        var read = AppliedListFile.Parse(json);

        Assert.Null(read.Error);
        Assert.Equal(["d", "e"], read.Searches.Select(s => s.Id));
        Assert.Equal(SavedSearches.MaxNameLength, read.Searches[0].Name.Length);
        Assert.Equal(SavedSearches.MaxQueryLength, read.Searches[0].Query.Length);
    }
}
