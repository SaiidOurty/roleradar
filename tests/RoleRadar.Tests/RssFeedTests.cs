using RoleRadar.Core;
using RoleRadar.Infrastructure.Demo;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class RssFeedTests
{
    private static readonly MarketSnapshot Snapshot = MarketAnalyzer.Analyze(DemoData.Generate(Now), Now);

    [Fact]
    public void Feed_lists_matching_roles_newest_first_with_absolute_links()
    {
        var doc = RssFeed.Build(Snapshot.Roles, new Uri("https://roleradar.example/"), new RoleQuery(Q: "senior"), Now);

        var channel = doc.Root!.Element("channel")!;
        Assert.Contains("senior", channel.Element("title")!.Value);
        var items = channel.Elements("item").ToList();
        Assert.NotEmpty(items);
        Assert.All(items, i =>
        {
            Assert.Contains("senior", i.Element("title")!.Value, StringComparison.OrdinalIgnoreCase);
            Assert.StartsWith("https://roleradar.example/roles/", i.Element("link")!.Value);
        });
        var dates = items.Select(i => DateTimeOffset.Parse(i.Element("pubDate")!.Value)).ToList();
        Assert.Equal(dates.OrderByDescending(d => d), dates);
    }

    [Fact]
    public void Search_text_is_escaped_in_the_feed()
    {
        var xml = RssFeed.Build(Snapshot.Roles, new Uri("https://roleradar.example/"), new RoleQuery(Q: "<script>"), Now).ToString();
        Assert.DoesNotContain("<script>", xml);
    }
}
