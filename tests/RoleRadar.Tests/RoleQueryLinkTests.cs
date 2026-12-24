using RoleRadar.Core;

namespace RoleRadar.Tests;

/// <summary>A role search's URL parameters read back into the same search (#72), for the page, the API and saved searches.</summary>
public class RoleQueryLinkTests
{
    private static readonly VisitorLocation Island = new("Newport, Isle of Wight", new(50.7, -1.29), IsPostcodeDistrict: false);

    public static TheoryData<RoleQuery> Searches => new()
    {
        new RoleQuery(),
        new RoleQuery(70, "react senior", "javascript", true, WorkMode.Remote, true, Ir35.Outside, Verdict.LikelyReal),
        new RoleQuery(Q: "C# & .NET / 100% remote?", Contract: false, Mode: WorkMode.Office, Verdict: Verdict.TreatWithCaution),
        new RoleQuery(Category: "data", Contract: true, Ir35: Ir35.Inside, Verdict: Verdict.MixedSignals, Mode: WorkMode.Hybrid),
        new RoleQuery(Near: Island),
        new RoleQuery(Near: Island, Radius: 10, IncludeRemote: false, IncludeUnlocated: true),
        new RoleQuery(Skills: SkillSet.Of("SQL", "C#", "Certifications (CISSP, CISM...)")),   // #162: a name with a comma
    };

    [Theory, MemberData(nameof(Searches))]
    public void A_search_reads_back_from_its_own_parameters(RoleQuery search)
    {
        var read = RoleQueryLink.Read(ValuesOf(search.ToQueryString()));

        Assert.Empty(read.Problems);
        // The place is a label, looked up afterwards; a link always states its radius, the default included.
        Assert.Equal(search with { Near = null, Radius = search.Near is null ? null : search.RadiusMiles }, read.Query);
        Assert.Equal(search.Near?.Label, read.Near);
    }

    [Fact]
    public void The_query_string_is_the_parameters_escaped()
    {
        var search = new RoleQuery(Q: "C# & .NET", Near: Island, Radius: 50);

        Assert.Equal(search.ToQueryString(), string.Join('&', search.ToParameters().Select(p => $"{p.Name}={Uri.EscapeDataString(p.Value)}")));
        Assert.All(search.ToParameters(), p => Assert.Contains(p.Name, RoleQueryLink.Names));
    }

    [Fact]
    public void A_place_not_looked_up_yet_keeps_its_label_and_distance_choices()
    {
        Assert.Equal("category=all&near=Leeds&radius=10&unlocated=true",
            new RoleQuery(Radius: 10, IncludeUnlocated: true).ToQueryString(nearLabel: "Leeds"));
        Assert.Equal("category=all&near=CB2&radius=25", new RoleQuery(Near: new("CB2", new(52.2, 0.12), true)).ToQueryString(nearLabel: "Leeds"));
        Assert.Equal("category=all", new RoleQuery(Radius: 10).ToQueryString(nearLabel: " "));
    }

    [Theory]
    [InlineData("mode=sometimes", "mode", "mode must be remote, hybrid or office.")]
    [InlineData("mode=2", "mode", "mode must be remote, hybrid or office.")]           // names only, not enum numbers
    [InlineData("mode=unknown", "mode", "mode must be remote, hybrid or office.")]
    [InlineData("ir35=maybe", "ir35", "ir35 must be outside or inside.")]
    [InlineData("verdict=great", "verdict", "verdict must be likelyreal, mixedsignals or treatwithcaution.")]
    [InlineData("minScore=high", "minScore", "minScore must be a whole number.")]
    [InlineData("sponsor=yes", "sponsor", "sponsor must be true or false.")]
    [InlineData("category=astrology", "category", "Unknown category.")]
    [InlineData("near=CB2%201TN", "near", "near takes a town, city or postcode district: send CB2, not a full postcode.")]
    [InlineData("near=CB2&radius=7", "radius", "radius must be 5, 10, 25, 50, 100 (miles).")]
    [InlineData("radius=10", "radius", "radius, remote and unlocated need near (a town, city or postcode district).")]
    [InlineData("skills=Juggling%7CC%23", "skills", "Unknown skill: Juggling. Skill names are as /api/roles lists them, separated by |.")]
    [InlineData("unlocated=true", "unlocated", "radius, remote and unlocated need near (a town, city or postcode district).")]
    public void A_bad_value_is_named_and_left_out_and_the_rest_is_kept(string bad, string parameter, string message)
    {
        var read = RoleQueryLink.Read(ValuesOf($"q=react&{bad}"));

        var problem = Assert.Single(read.Problems);
        Assert.Equal((parameter, message), (problem.Parameter, problem.Message));
        Assert.Equal("react", read.Query.Q);
    }

    [Fact]
    public void Skills_are_read_whatever_their_case_and_kept_under_their_own_names()
    {
        var read = RoleQueryLink.Read(ValuesOf("skills=sql%7C%20c%23%20%7Cpower%20bi%7C"));

        Assert.Empty(read.Problems);
        Assert.Equal(SkillSet.Of("C#", "Power BI", "SQL"), read.Query.Skills);
        Assert.Equal("category=all&skills=C%23%7CPower%20BI%7CSQL", read.Query.ToQueryString());
    }

    [Fact]
    public void Several_bad_values_are_all_named_in_parameter_order()
    {
        var read = RoleQueryLink.Read(ValuesOf("verdict=great&mode=sometimes&radius=10"));

        Assert.Equal(["mode", "verdict", "radius"], read.Problems.Select(p => p.Parameter));
        Assert.Equal(new RoleQuery(), read.Query);
    }

    [Fact]
    public void Values_are_read_whatever_their_case_and_all_means_every_category()
    {
        var read = RoleQueryLink.Read(ValuesOf("category=ALL&mode=Remote&verdict=LikelyReal&sponsor=True&near=%20Leeds%20"));

        Assert.Empty(read.Problems);
        Assert.Equal(new RoleQuery(VisaSponsor: true, Mode: WorkMode.Remote, Verdict: Verdict.LikelyReal), read.Query);
        Assert.Equal("Leeds", read.Near);
    }

    [Fact]
    public void A_query_string_is_read_as_a_browser_writes_it()
    {
        var read = RoleQueryLink.ReadQueryString("?q=senior+react%20dev&MODE=remote&q=ignored&near=Newport%2C%20Isle%20of%20Wight&flag&=x");

        Assert.Empty(read.Problems);
        Assert.Equal(new RoleQuery(Q: "senior react dev", Mode: WorkMode.Remote, Radius: null), read.Query with { Radius = null });
        Assert.Equal("Newport, Isle of Wight", read.Near);
        Assert.Equal(new RoleQuery(), RoleQueryLink.ReadQueryString("").Query);
        Assert.Equal("100%", RoleQueryLink.ReadQueryString("q=100%").Query.Q);   // a stray % is kept, not an error
    }

    /// <summary>A query string as the page and API see it: one value per name, unescaped.</summary>
    private static Func<string, string?> ValuesOf(string query)
    {
        var values = query.Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2))
            .ToDictionary(p => p[0], p => Uri.UnescapeDataString(p.Length > 1 ? p[1] : ""), StringComparer.OrdinalIgnoreCase);
        return name => values.GetValueOrDefault(name);
    }
}
