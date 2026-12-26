using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using RoleRadar.Core;
using RoleRadar.Web.Components.Shared;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// Fix prompt round 2, PR 3: requirements many people can't offer, read from the advert. The first two cases are the
/// shortlisted roles from the 25 Dec audit (reed-57671509, reed-57558410); the hedged lines are civil-service
/// boilerplate seen on live adverts the same day. Wording that says a thing is optional ("would be useful", "desirable")
/// isn't a requirement either.
/// </summary>
public class HardRequirementsTests
{
    [Theory]
    [InlineData("Unfortunately we can only consider sole UK Nationals due to security clearance restrictions.", HardRequirement.UkNationalOnly)]   // reed-57671509
    [InlineData("Active SC Clearance Required", HardRequirement.ScClearance)]   // reed-57558410
    [InlineData("You must hold active SC (security check) clearance, or be eligible to gain it.", HardRequirement.ScClearance)]
    [InlineData("Senior Node.js Developer | Newcastle | Hybrid | SC eligibility required", HardRequirement.ScClearance)]
    [InlineData("A contract for a DevOps engineer with active enhanced DV clearance.", HardRequirement.DvClearance)]
    [InlineData("It is a requirement to obtain Developed Vetting (DV) clearance.", HardRequirement.DvClearance)]
    [InlineData("Candidates will need NPPV3 vetting to work with the police force.", HardRequirement.Nppv)]
    [InlineData("Candidates must be eligible for BPSS clearance (up to 8 weeks processing).", HardRequirement.Bpss)]
    [InlineData("You must hold a full UK driving licence and have your own transport.", HardRequirement.DrivingLicence)]
    [InlineData("This role works a 24/7 shift pattern, including nights.", HardRequirement.ShiftWork)]
    [InlineData("You will participate in an on-call rota, one week in six.", HardRequirement.OnCall)]
    public void A_requirement_stated_in_the_advert_is_found(string line, HardRequirement expected) =>
        Assert.Contains(expected, HardRequirements.In("About the role.\n" + line));

    [Theory]
    [InlineData("Some posts are restricted to sole UK nationals for security reasons; you may be asked about it.")]
    [InlineData("National security vetting may apply, this could include meeting the requirements for SC or DV.")]
    [InlineData("We champion shift-left testing and welcome a paradigm shift in quality.")]
    [InlineData("A driving licence would be useful but isn't needed.")]
    [InlineData("You'll support remote users, including call handling for the service desk.")]
    public void Hedged_boilerplate_and_everyday_words_are_not_requirements(string line) =>
        Assert.Empty(HardRequirements.In(line));

    [Fact]
    public void A_cleared_title_counts_before_the_full_advert_is_read()
    {
        var role = Cluster(Listing("DevOps Engineer - SC Cleared"));

        Assert.Equal([HardRequirement.ScClearance], role.Requirements);
        Assert.True(HardRequirements.NeedsClearance(role));
    }

    [Fact]
    public void Requirements_read_from_the_full_advert_are_kept_as_codes_and_any_advert_of_the_role_counts()
    {
        var read = Listing("Software Engineer", description: "C# role in Bristol");
        AdvertText.Apply(read, new AdvertDetails(null, null, null, null,
            "We can only consider sole UK Nationals. You must hold a full UK driving licence."), Now);
        var other = Listing("Software Engineer", description: "C# role in Bristol");

        Assert.Contains("req.uk-national", read.TextSignals);
        Assert.Equal([HardRequirement.UkNationalOnly, HardRequirement.DrivingLicence], Cluster(other, read).Requirements);
        Assert.False(HardRequirements.NeedsClearance(Cluster(other, read)));   // nationality isn't clearance
    }

    [Fact]
    public void A_bpss_check_alone_isnt_hidden_by_the_clearance_filter()
    {
        var bpss = Role(Listing("Data Analyst", description: "Data Analyst, BPSS clearance required"));
        var sc = Role(Listing("Data Analyst - SC Cleared"));
        var none = Role(Listing("Data Analyst"));

        var shown = new RoleQuery(IncludeClearance: false).Apply([bpss, sc, none]).ToList();

        Assert.Equal([bpss, none], shown);
    }

    [Fact]
    public void The_clearance_filter_survives_a_link()
    {
        var query = new RoleQuery(IncludeClearance: false);

        // Round 3, PR 07: the link says what the box does.
        Assert.Contains("hideClearance=1", query.ToQueryString());
        Assert.DoesNotContain("clearance=false", query.ToQueryString());
        Assert.False(RoleQueryLink.ReadQueryString(query.ToQueryString()).Query.IncludeClearance);
        Assert.True(RoleQueryLink.ReadQueryString("").Query.IncludeClearance);
    }

    [Theory]
    [InlineData("clearance=false", false)]   // links saved before round 3
    [InlineData("clearance=true", true)]
    [InlineData("hideClearance=1", false)]
    [InlineData("hideClearance=true", false)]
    [InlineData("hideClearance=0", true)]
    public void Old_and_new_clearance_links_both_open(string link, bool included)
    {
        var reading = RoleQueryLink.ReadQueryString(link);

        Assert.Empty(reading.Problems);
        Assert.Equal(included, reading.Query.IncludeClearance);
    }

    [Fact]
    public void A_hide_value_that_isnt_1_or_0_is_refused() =>
        Assert.Equal(RoleQueryLink.HideClearance, Assert.Single(RoleQueryLink.ReadQueryString("hideClearance=yes").Problems).Parameter);

    [Fact]
    public void Sole_uk_nationals_roles_hide_with_their_own_box_and_link()
    {
        // reed-57671509 asks for sole UK nationals; reed-57558410 for active SC clearance.
        var nationals = Role(Listing("Software Engineer", description: "We can only consider sole UK Nationals for this role."));
        var sc = Role(Listing("Software Engineer", description: "Active SC Clearance Required."));
        var open = Role(Listing("Software Engineer"));

        var query = new RoleQuery(IncludeUkNationalsOnly: false);

        Assert.Equal([sc, open], query.Apply([nationals, sc, open]).ToList());
        Assert.Equal([nationals, open], new RoleQuery(IncludeClearance: false).Apply([nationals, sc, open]).ToList());
        Assert.Contains("hideUkNationalsOnly=1", query.ToQueryString());
        Assert.False(RoleQueryLink.ReadQueryString(query.ToQueryString()).Query.IncludeUkNationalsOnly);
    }

    [Fact]
    public async Task The_role_card_shows_each_requirement_as_a_badge_with_its_meaning()
    {
        var role = Role(Listing("Software Engineer", description: "We can only consider sole UK Nationals. Active SC Clearance Required."));

        await using var services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var html = System.Net.WebUtility.HtmlDecode(await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<RoleCard>(ParameterView.FromDictionary(new Dictionary<string, object?>
                { ["Role"] = role, ["Now"] = Now }))).ToHtmlString()));

        Assert.Contains(">SC clearance</span>", html);
        Assert.Contains(">Sole UK nationals only</span>", html);
        Assert.Contains("five years living in the UK", html);
    }
}
