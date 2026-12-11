using RoleRadar.Core;
using RoleRadar.Infrastructure.Demo;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class ApiModelTests
{
    private static readonly MarketSnapshot Snapshot = MarketAnalyzer.Analyze(DemoData.Generate(Now), Now);

    [Fact]
    public void Summary_carries_the_role_score_and_salary()
    {
        var role = Snapshot.Roles.First(r => r.Cluster.DisclosedSalary is not null);
        var s = RoleSummary.From(role);

        Assert.Equal(role.Cluster.Key, s.Id);
        Assert.Equal(role.Signal.Score, s.Score);
        Assert.Equal(role.Cluster.Listings.Count, s.Adverts);
        Assert.False(s.Salary!.Estimated);
        Assert.Equal(role.Cluster.DisclosedSalary!.Value.Min, s.Salary.Min);
        Assert.Equal(role.Signal.Flags.Count, s.Flags.Count);
    }

    [Fact]
    public void Query_filters_by_minimum_score_and_title_case_insensitively()
    {
        var high = new RoleQuery(MinScore: 70).Apply(Snapshot.Roles).ToList();
        Assert.NotEmpty(high);
        Assert.All(high, r => Assert.True(r.Signal.Score >= 70));

        var junior = new RoleQuery(Q: "  junior ").Apply(Snapshot.Roles).ToList();
        Assert.NotEmpty(junior);
        Assert.All(junior, r => Assert.Contains("junior", r.Cluster.Title, StringComparison.OrdinalIgnoreCase));

        Assert.Equal(Snapshot.Roles.Count, new RoleQuery().Apply(Snapshot.Roles).Count());
    }

    [Fact]
    public void Query_filters_by_category()
    {
        var dotnet = new RoleQuery(Category: "dotnet").Apply(Snapshot.Roles).ToList();
        Assert.NotEmpty(dotnet);
        Assert.All(dotnet, r => Assert.Equal("dotnet", RoleSummary.From(r).Category));
        Assert.Equal(dotnet.Count, Snapshot.StatsFor("dotnet").UniqueRoles);
        Assert.Empty(new RoleQuery(Category: "rust").Apply(Snapshot.Roles.Where(r => r.Cluster.Category != "rust")));
    }

    [Fact]
    public void Feed_names_the_category_and_keeps_it_in_its_own_link()
    {
        var doc = RssFeed.Build(Snapshot.Roles, new Uri("https://roleradar.example/"), new RoleQuery(Category: "dotnet"), Now);
        var channel = doc.Root!.Element("channel")!;

        Assert.Equal("Role Radar: new .NET / C# roles", channel.Element("title")!.Value);
        Assert.Contains("category=dotnet", channel.Element("generator")!.Value);
    }
}
