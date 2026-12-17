using RoleRadar.Core;
using RoleRadar.Web.Components.Shared;

namespace RoleRadar.Tests;

/// <summary>F1.4 (#88): the "List | Map" choice in the link.</summary>
public class RoleListViewTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("list", false)]
    [InlineData("map", true)]
    [InlineData(" MAP ", true)]
    [InlineData("globe", null)]   // left out and named, like other bad link values
    public void A_link_chooses_the_list_or_the_map(string? value, bool? map) => Assert.Equal(map, RoleListView.Read(value));

    [Fact]
    public void The_view_is_not_part_of_a_search_so_a_saved_search_is_the_same_in_either_view()
    {
        var onMap = RoleQueryLink.ReadQueryString("?category=dotnet&q=senior&near=LS1&view=map");
        var asList = RoleQueryLink.ReadQueryString("?category=dotnet&q=senior&near=LS1");

        Assert.Equal(asList.Query.ToQueryString(asList.Near), onMap.Query.ToQueryString(onMap.Near));
        Assert.DoesNotContain("view", onMap.Query.ToQueryString(onMap.Near));
        Assert.Empty(onMap.Problems);
    }
}
