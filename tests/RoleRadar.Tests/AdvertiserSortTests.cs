using RoleRadar.Core;

namespace RoleRadar.Tests;

public class AdvertiserSortTests
{
    private static AdvertiserReport Report(string name, PosterType type = PosterType.Agency, int adverts = 5, int roles = 3,
        int reposted = 0, int score = 70) =>
        new(name.ToLowerInvariant(), name, type, adverts, roles, reposted, 0, 0, score);

    private static readonly AdvertiserReport[] Reports =
    [
        Report("hays", adverts: 9, score: 60),
        Report("Acme Ltd", PosterType.DirectEmployer, adverts: 3, score: 90),
        Report("Zebra Recruitment", adverts: 12, reposted: 2, score: 40),
        Report("bluefin", PosterType.Unknown, adverts: 3, score: 75),
    ];

    private static string[] Names(AdvertiserOrder order, bool descending) =>
        AdvertiserSort.Apply(Reports, order, descending).Select(a => a.Name).ToArray();

    [Fact]
    public void Names_sort_a_to_z_ignoring_case_and_can_be_reversed()
    {
        Assert.Equal(["Acme Ltd", "bluefin", "hays", "Zebra Recruitment"], Names(AdvertiserOrder.Name, descending: false));
        Assert.Equal(["Zebra Recruitment", "hays", "bluefin", "Acme Ltd"], Names(AdvertiserOrder.Name, descending: true));
    }

    [Fact]
    public void Type_groups_agencies_then_employers_then_unknown_with_the_biggest_first_in_each() =>
        Assert.Equal(["Zebra Recruitment", "hays", "Acme Ltd", "bluefin"], Names(AdvertiserOrder.Type, descending: false));

    [Fact]
    public void Numbers_sort_biggest_first_and_ties_fall_back_to_adverts_then_name()
    {
        Assert.Equal(["Zebra Recruitment", "hays", "Acme Ltd", "bluefin"], Names(AdvertiserOrder.Adverts, descending: true));
        Assert.Equal(["Zebra Recruitment", "hays", "Acme Ltd", "bluefin"], Names(AdvertiserOrder.Roles, descending: true));   // all 3 roles
        Assert.Equal(["Zebra Recruitment", "hays", "bluefin", "Acme Ltd"], Names(AdvertiserOrder.Score, descending: false));  // worst first
    }

    [Theory]
    [InlineData(AdvertiserOrder.Name, false)]
    [InlineData(AdvertiserOrder.Type, false)]
    [InlineData(AdvertiserOrder.Adverts, true)]
    [InlineData(AdvertiserOrder.RepostRate, true)]
    public void Text_starts_a_to_z_and_numbers_start_biggest_first(AdvertiserOrder order, bool descending) =>
        Assert.Equal(descending, AdvertiserSort.DescendingByDefault(order));
}
