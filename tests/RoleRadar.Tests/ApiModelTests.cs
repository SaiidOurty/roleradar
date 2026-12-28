using RoleRadar.Core;
using RoleRadar.Web.Api.Contracts;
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

    [Fact]
    public void Title_search_matches_every_word_in_any_order()
    {
        var senior = Snapshot.Roles.First(r => r.Cluster.Title.StartsWith("Senior .NET", StringComparison.Ordinal) && r.Cluster.Title.Contains("Developer", StringComparison.Ordinal));

        Assert.Contains(senior, new RoleQuery(Q: "developer senior").Apply(Snapshot.Roles));
        Assert.Contains(senior, new RoleQuery(Q: "Senior .NET").Apply(Snapshot.Roles));
        Assert.DoesNotContain(senior, new RoleQuery(Q: "senior python").Apply(Snapshot.Roles));
    }

    [Fact]
    public void Query_filters_by_verdict()
    {
        var caution = new RoleQuery(Verdict: Verdict.TreatWithCaution).Apply(Snapshot.Roles).ToList();
        Assert.All(caution, r => Assert.Equal(Verdict.TreatWithCaution, r.Signal.Verdict));
        Assert.Equal(Snapshot.Roles.Count(r => r.Signal.Verdict == Verdict.TreatWithCaution), caution.Count);
    }

    [Fact]
    public void Query_string_carries_every_filter_and_cuts_long_searches()
    {
        var query = new RoleQuery(70, " react senior ", "javascript", true, WorkMode.Remote, true, Ir35.Outside, Verdict.LikelyReal);

        Assert.Equal("category=javascript&q=react%20senior&minScore=70&sponsor=true&mode=remote&contract=true&ir35=outside&verdict=likelyreal",
            query.ToQueryString());
        Assert.Equal("category=all", new RoleQuery().ToQueryString());   // the category is always stated (#100)
        Assert.Equal("category=all&q=" + new string('a', RoleQuery.MaxQueryLength), new RoleQuery(Q: new string('a', 500)).ToQueryString());
    }

    [Fact]
    public void A_pasted_advert_finds_its_role_and_reuses_the_cached_fingerprints()
    {
        var role = Snapshot.Roles.First(r => r.Cluster.Listings[0].Description.Length > 100);
        var advert = role.Cluster.Listings[0];

        var matches = Snapshot.SimilarTo("", advert.Description);

        Assert.Equal(role, matches[0].Role);
        Assert.Equal(1.0, matches[0].Similarity, 3);
        Assert.Equal(LikenessKind.SimilarText, matches[0].Kind);
        Assert.Same(Snapshot.AdvertShingles, Snapshot.AdvertShingles);
        Assert.Empty(Snapshot.SimilarTo("", ""));
    }
}
