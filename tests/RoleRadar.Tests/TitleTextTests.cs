using RoleRadar.Core;
using RoleRadar.Web;

using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>#134: titles 25–60 characters, brand last and dropped when it doesn't fit, role titles told apart by place.</summary>
public class PageTitleTests
{
    [Fact]
    public void The_brand_goes_last_and_is_dropped_when_it_would_push_past_the_limit()
    {
        Assert.Equal("Market insights · Role Radar", TitleText.WithBrand("Market insights"));
        var long_ = "Senior Platform Engineer, Kubernetes and Terraform, London";      // 58 characters
        Assert.Equal(long_, TitleText.WithBrand(long_));
    }

    [Fact]
    public void A_title_too_long_even_without_the_brand_is_cut_on_a_word_boundary()
    {
        var title = TitleText.WithBrand("Principal Software Engineer for Cloud Native Payments Infrastructure Platform Team");

        Assert.True(title.Length <= TitleText.Longest, title);
        Assert.EndsWith("…", title);
        Assert.DoesNotContain("Infrastructure Platform", title);
    }

    [Fact]
    public void A_role_title_carries_its_place_so_same_named_roles_differ()
    {
        Assert.Equal(".NET Developer, Swansea · Role Radar", TitleText.ForRole(Role(Listing(title: ".NET Developer", location: "Swansea"))));
        Assert.NotEqual(TitleText.ForRole(Role(Listing(title: ".NET Developer", location: "Swansea"))),
                        TitleText.ForRole(Role(Listing(title: ".NET Developer", location: "Southampton"))));
    }

    [Theory]
    [InlineData("DevOps Engineer Practicum | No experience needed (Ref: 7501)", "London", "DevOps Engineer Practicum | No experience needed, London")]
    [InlineData("Data Engineer - REF 1234", "Leeds", "Data Engineer, Leeds · Role Radar")]
    [InlineData("Data Engineer (Job Ref: AB-12)", "Leeds", "Data Engineer, Leeds · Role Radar")]
    [InlineData("Football Data Referee", "Leeds", "Football Data Referee, Leeds · Role Radar")]
    [InlineData("Prefect Engineer", "Leeds", "Prefect Engineer, Leeds · Role Radar")]
    [InlineData("Data Engineer Reference Data", "Leeds", "Data Engineer Reference Data, Leeds · Role Radar")]
    public void Advert_reference_noise_is_dropped_from_the_title(string title, string place, string expected) =>
        Assert.Equal(expected, TitleText.ForRole(Role(Listing(title: title, location: place))));

    [Fact]
    public void A_role_without_a_place_still_gets_a_title()
    {
        Assert.Equal("Data Engineer · Role Radar", TitleText.ForRole(Role(Listing(title: "Data Engineer", location: " "))));
    }

    [Fact]
    public void Every_fixed_page_title_is_25_to_60_characters()
    {
        foreach (var page in SitePages.All)
            Assert.InRange(page.Title.Length, TitleText.Shortest, TitleText.Longest);
    }

    [Fact]
    public void Category_names_are_descriptive_link_text()
    {
        // Lighthouse flags link text such as "go", "more" or "here"; category names are used as link text.
        string[] generic = ["go", "here", "more", "this", "start", "click here", "read more", "learn more"];
        Assert.DoesNotContain(Categories.All, c => generic.Contains(c.Name.Trim().ToLowerInvariant()));
    }
}
