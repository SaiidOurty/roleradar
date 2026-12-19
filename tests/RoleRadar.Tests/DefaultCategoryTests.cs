using RoleRadar.Core;
using RoleRadar.Web.Components.Shared;

namespace RoleRadar.Tests;

/// <summary>#100: the pages default to all of UK tech, links always state the category, and old saved searches keep meaning .NET.</summary>
public class DefaultCategoryTests
{
    [Fact]
    public void A_search_link_always_states_its_category()
    {
        Assert.Equal("category=all&q=react", new RoleQuery(Q: "react").ToQueryString());
        Assert.Equal("category=dotnet&q=react", new RoleQuery(Q: "react", Category: "dotnet").ToQueryString());
        Assert.Equal(("category", "all"), new RoleQuery().ToParameters().Single());
    }

    [Fact]
    public void A_link_without_a_category_reads_as_all_tech_everywhere()
    {
        var link = RoleQueryLink.ReadQueryString("?q=react");

        Assert.Null(link.Query.Category);                     // the API and RSS read it this way already
        Assert.Null(CategoryLinks.Resolve(null));             // and now the pages do too
        Assert.Equal(link.Query.ToQueryString(), RoleQueryLink.ReadQueryString("?category=all&q=react").Query.ToQueryString());
    }

    [Theory]
    [InlineData("q=react", "category=dotnet&q=react")]                    // saved without a category: it meant .NET
    [InlineData("", "category=dotnet")]
    [InlineData("?mode=remote", "category=dotnet&mode=remote")]
    [InlineData("category=all&q=react", "category=all&q=react")]          // stated: left alone
    [InlineData("q=react&category=python", "q=react&category=python")]
    [InlineData("Category=Data", "Category=Data")]
    public void A_saved_search_without_a_category_keeps_meaning_dotnet(string saved, string loaded)
    {
        var search = new SavedSearch("id", "name", saved, DateTimeOffset.UnixEpoch);

        Assert.Equal(loaded, SavedSearches.StateCategory([search]).Single().Query);
    }

    [Fact]
    public void An_imported_search_without_a_category_keeps_meaning_dotnet()
    {
        var imported = new SavedSearch("a", "Old .NET search", "q=senior", DateTimeOffset.UnixEpoch);

        var merge = SavedSearches.Merge([], [imported]);

        Assert.Equal("category=dotnet&q=senior", merge.Searches.Single().Query);
    }

    [Fact]
    public void An_import_matches_a_saved_search_by_what_it_finds_once_its_category_is_stated()
    {
        var saved = new SavedSearch("a", "Mine", "category=dotnet&q=senior", DateTimeOffset.UnixEpoch);
        var imported = new SavedSearch("b", "Same, old file", "q=senior", DateTimeOffset.UnixEpoch);

        Assert.Equal(0, SavedSearches.Merge([saved], [imported]).Added);
    }
}
