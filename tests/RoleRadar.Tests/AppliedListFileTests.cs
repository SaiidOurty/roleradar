using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class AppliedListFileTests
{
    private static AppliedRole Applied(string key, DateTimeOffset at, string? via = null, params string[] adverts) =>
        new(key, $"Role {key}", adverts.Length == 0 ? [$"reed:{key}"] : adverts, via, at);

    [Fact]
    public void An_exported_list_imports_back_unchanged()
    {
        var list = new[] { Applied("a", Now.AddDays(-3), "Hays"), Applied("b", Now, null, "reed:1", "adzuna:2") };

        var read = AppliedListFile.Parse(AppliedListFile.Serialize(list, Now));

        Assert.Null(read.Error);
        Assert.Equal(list.Select(a => (a.Key, a.Title, a.Via, a.AppliedAt)), read.Applications.Select(a => (a.Key, a.Title, a.Via, a.AppliedAt)));
        Assert.Equal(["reed:1", "adzuna:2"], read.Applications[1].Adverts);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"format":"something.else","version":1,"applications":[]}""")]
    [InlineData("""{"format":"roleradar.applied","version":1}""")]
    public void Anything_but_a_role_radar_list_is_refused(string json)
    {
        var read = AppliedListFile.Parse(json);
        Assert.NotNull(read.Error);
        Assert.Empty(read.Applications);
    }

    [Fact]
    public void A_list_from_a_newer_version_is_refused_with_a_reason() =>
        Assert.Contains("newer version", AppliedListFile.Parse("""{"format":"roleradar.applied","version":99,"applications":[]}""").Error);

    [Fact]
    public void Edited_files_are_cleaned_rather_than_trusted()
    {
        var json = $$"""
            {"format":"roleradar.applied","version":1,"applications":[
              null,
              {"key":"","title":"No key"},
              {"key":"k","title":"{{new string('x', 5_000)}}","adverts":["a","a",""],"via":"  Hays  ","appliedAt":"2026-12-01T00:00:00Z"}
            ]}
            """;

        var a = Assert.Single(AppliedListFile.Parse(json).Applications);

        Assert.Equal(300, a.Title.Length);
        Assert.Equal(["a"], a.Adverts);
        Assert.Equal("Hays", a.Via);
    }

    [Fact]
    public void Importing_adds_new_roles_and_combines_ones_already_saved()
    {
        var saved = new[] { Applied("a", Now.AddDays(-1), "Hays", "reed:1") };
        var imported = new[] { Applied("a", Now.AddDays(-5), "Other agency", "reed:1", "reed:2"), Applied("b", Now) };

        var merge = Applications.Merge(saved, imported);

        Assert.Equal(1, merge.Added);
        Assert.Equal(1, merge.Updated);
        var a = merge.Applications.Single(x => x.Key == "a");
        Assert.Equal(["reed:1", "reed:2"], a.Adverts);
        Assert.Equal("Hays", a.Via);                     // the note saved here wins
        Assert.Equal(Now.AddDays(-5), a.AppliedAt);      // the earlier date
    }

    [Fact]
    public void Importing_the_same_list_twice_changes_nothing()
    {
        var list = new[] { Applied("a", Now, "Hays") };
        var merge = Applications.Merge(list, list);
        Assert.Equal((0, 0), (merge.Added, merge.Updated));
        Assert.Single(merge.Applications);
    }
}
