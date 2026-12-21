using RoleRadar.Core;
using RoleRadar.Web.Api.Contracts;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class WorkArrangementTests
{
    private static WorkArrangement Read(string description, string title = "Software Engineer", string location = "Leeds",
        decimal? min = 50_000, decimal? max = 60_000) =>
        WorkArrangements.Read(Listing(title: title, description: description, location: location, min: min, max: max));

    [Theory]
    [InlineData("This is a fully remote role open to candidates across the UK.")]
    [InlineData("100% remote, with occasional team socials.")]
    [InlineData("We are a remote-first company.")]
    [InlineData("You will be working remotely with a friendly team.")]
    [InlineData("Remote working available for the right candidate.")]
    public void Remote_working_is_read(string text) => Assert.Equal(WorkMode.Remote, Read(text).Mode);

    [Fact]
    public void A_remote_label_in_the_title_or_location_counts()
    {
        Assert.Equal(WorkMode.Remote, Read("Build our APIs.", title: "Senior .NET Developer - Remote").Mode);
        Assert.Equal(WorkMode.Remote, Read("Build our APIs.", title: "Python Engineer (Remote, UK)").Mode);
        Assert.Equal(WorkMode.Remote, Read("Build our APIs.", location: "Remote").Mode);
    }

    [Theory]
    [InlineData("Support remote desktop services and remote monitoring tools.")]
    [InlineData("Experience of hybrid cloud and hybrid apps is essential.")]
    [InlineData("You will manage our hybrid infrastructure across Azure and on-prem.")]
    public void Technology_words_are_not_working_patterns(string text) => Assert.Equal(WorkMode.Unknown, Read(text).Mode);

    [Theory]
    [InlineData("Hybrid working, 2 days a week in the office.", 2)]
    [InlineData("This role is hybrid with three days per week on site.", 3)]
    [InlineData("Expect 1 day in the office each week.", 1)]
    [InlineData("Hybrid (2-3 days onsite).", 2)]
    public void Hybrid_working_reads_the_office_days(string text, int days)
    {
        var read = Read(text);
        Assert.Equal(WorkMode.Hybrid, read.Mode);
        Assert.Equal(days, read.OfficeDays);
        Assert.StartsWith("Hybrid, ", read.ModeText);
    }

    [Fact]
    public void Hybrid_without_days_is_just_hybrid()
    {
        var read = Read("Flexible hybrid working model in our Leeds office.");
        Assert.Equal(WorkMode.Hybrid, read.Mode);
        Assert.Null(read.OfficeDays);
        Assert.Equal("Hybrid", read.ModeText);
    }

    [Theory]
    [InlineData("This is a fully office-based role.")]
    [InlineData("You will work 5 days a week in the office.")]
    [InlineData("This is an on-site role at our Bristol facility.")]
    public void Office_working_is_read(string text) => Assert.Equal(WorkMode.Office, Read(text).Mode);

    [Fact]
    public void Silence_is_unknown_not_a_guess() =>
        Assert.Equal(WorkArrangement.Unknown, Read("Join our team building trading systems in C#."));

    [Theory]
    [InlineData("6 month contract, outside IR35, £550 per day.", Ir35.Outside)]
    [InlineData("Contract role. IR35 status: Inside.", Ir35.Inside)]
    [InlineData("Initial 3 month contract inside IR35 via umbrella.", Ir35.Inside)]
    [InlineData("Day rate contract, IR35 determination TBC.", Ir35.Unknown)]
    [InlineData("Contract, inside/outside IR35 depending on the client.", Ir35.Unknown)]
    public void Contract_terms_and_ir35_are_read(string text, Ir35 ir35)
    {
        var read = Read(text);
        Assert.True(read.Contract);
        Assert.Equal(ir35, read.Ir35);
    }

    [Fact]
    public void A_day_rate_means_a_contract() =>
        Assert.True(Read("Join our platform team.", min: 450, max: 550).Contract);

    private static WorkArrangement ReadTyped(string? boardType, string description = "Build our APIs.", decimal? min = 50_000,
        decimal? max = 60_000, string? period = null)
    {
        var advert = Listing(description: description, min: min, max: max);
        advert.ContractType = boardType;
        advert.SalaryType = period;
        return WorkArrangements.Read(advert);
    }

    [Theory]   // #114: Reed's own job type decides first
    [InlineData("contract", "Build our APIs.", true)]
    [InlineData("permanent", "Initial 6 month contract, then permanent.", false)]
    [InlineData("permanent", "Contract role, apply now.", false)]
    [InlineData("temporary", "Contract role, apply now.", false)]
    [InlineData("temp", "Build our APIs.", false)]
    public void The_boards_job_type_decides_before_the_text(string type, string text, bool contract) =>
        Assert.Equal(contract, ReadTyped(type, text).Contract);

    private static WorkArrangement ReadTitled(string title, string? boardType, string text = "Build our APIs.", string? period = null,
        decimal pay = 50_000)
    {
        var advert = Listing(title: title, description: text, min: pay, max: pay);
        advert.ContractType = boardType;
        advert.SalaryType = period;
        return WorkArrangements.Read(advert);
    }

    [Theory]   // the employment term in the title beats Reed's "permanent" label
    [InlineData("Contract C# Developer")]
    [InlineData("Salesforce Developer - London - Contract - Investment Management")]
    [InlineData("Senior .NET Engineer (Contract)")]
    [InlineData(".NET Developer - Contract to Perm")]
    [InlineData("Data Engineer - contract-to-perm")]
    [InlineData("Python Contractor")]
    [InlineData("Freelance React Developer")]
    public void Contract_in_the_title_as_the_employment_term_beats_reeds_permanent_label(string title)
    {
        Assert.True(WorkArrangements.TitleSaysContract(title.ToLowerInvariant()));
        Assert.True(ReadTitled(title, "permanent").Contract);
    }

    [Theory]   // a job about contracts isn't a contract job
    [InlineData("Contracts Manager")]
    [InlineData("Commercial Contract Manager")]
    [InlineData("Contracts Administrator")]
    [InlineData("Contract Administrator - Software Licensing")]
    [InlineData("IT Contract Analyst")]
    [InlineData("Contract Management Specialist")]
    [InlineData("Senior Software Engineer")]
    public void Contract_as_part_of_a_job_name_is_not_the_employment_term(string title)
    {
        Assert.False(WorkArrangements.TitleSaysContract(title.ToLowerInvariant()));
        Assert.False(ReadTitled(title, "permanent").Contract);
    }

    [Theory]   // and the other way: "Permanent" or "Perm" in the title beats Reed's "contract" label
    [InlineData("Senior Java Developer - Permanent")]
    [InlineData("Data Analyst (Perm)")]
    [InlineData("QA Engineer - Temp to Perm")]
    public void Permanent_in_the_title_beats_reeds_contract_label(string title)
    {
        Assert.True(WorkArrangements.TitleSaysPermanent(title.ToLowerInvariant()));
        Assert.False(ReadTitled(title, "contract").Contract);
    }

    [Theory]
    [InlineData("Software Engineer - Permanent or Contract", "contract", true)]     // both: Reed's type decides
    [InlineData("Software Engineer - Permanent or Contract", "permanent", false)]
    [InlineData(".NET Developer - Contract to Perm", "contract", true)]              // contract to perm is a contract
    public void A_title_saying_both_leaves_it_to_the_next_rule(string title, string type, bool contract) =>
        Assert.Equal(contract, ReadTitled(title, type).Contract);

    [Fact]
    public void A_day_rate_beats_reeds_permanent_label_and_a_permanent_title() =>
        Assert.True(ReadTitled("Cyber Security Lead - Permanent", "permanent", period: "per day", pay: 600).Contract);

    [Fact]
    public void Hourly_pay_alone_is_not_a_contract() =>
        Assert.False(ReadTyped(null, min: 25, max: 30, period: "per hour").Contract);

    [Fact]
    public void Without_a_board_type_a_day_rate_or_contract_wording_still_means_a_contract()
    {
        Assert.True(ReadTyped(null, min: 450, max: 550, period: "per day").Contract);
        Assert.True(ReadTyped(null, "Contract role, apply now.").Contract);
        Assert.True(ReadTyped(null, "Hourly contract, 6 months.", min: 40, max: 50, period: "per hour").Contract);
    }

    [Theory]
    [InlineData("permanent")]
    [InlineData("temporary")]
    public void A_stated_ir35_status_means_a_contract_whatever_the_type_says(string type) =>
        Assert.True(ReadTyped(type, "Contract outside IR35.").Contract);

    [Theory]
    [InlineData("contract", "Build our APIs.", null, ContractEvidence.BoardContract)]
    [InlineData("permanent", "Contract role.", null, ContractEvidence.BoardNotContract)]
    [InlineData(null, "Contract role.", null, ContractEvidence.Text)]
    [InlineData(null, "Build our APIs.", "per day", ContractEvidence.DayRate)]
    [InlineData("permanent", "Build our APIs.", "per day", ContractEvidence.DayRate)]
    [InlineData("permanent", "Inside IR35.", null, ContractEvidence.Ir35)]
    [InlineData(null, "Build our APIs.", "per hour", ContractEvidence.None)]
    public void Each_advert_says_where_its_contract_status_came_from(string? type, string text, string? period, ContractEvidence expected)
    {
        var advert = Listing(description: text, min: period is null ? 50_000 : 450, max: period is null ? 60_000 : 500);
        advert.ContractType = type;
        advert.SalaryType = period;

        Assert.Equal(expected, WorkArrangements.Evidence(advert));
    }

    [Fact]
    public void A_permanent_contract_of_employment_is_not_a_contract_role() =>
        Assert.False(Read("Permanent role with a generous contract of employment and pension.").Contract);

    [Fact]
    public void A_role_takes_what_most_of_its_adverts_say()
    {
        var role = new RoleCluster
        {
            Key = "k",
            Listings =
            [
                Listing(description: "Hybrid, 2 days a week in the office. Contract outside IR35."),
                Listing(description: "Hybrid working with 2 days in the office."),
                Listing(description: "Build APIs in C#."),
            ],
        };
        var a = role.Arrangement;
        Assert.Equal(WorkMode.Hybrid, a.Mode);
        Assert.Equal(2, a.OfficeDays);
        Assert.Equal(Ir35.Outside, a.Ir35);
        Assert.True(a.Contract);
        Assert.Equal("Contract, outside IR35", a.ContractText);
    }

    [Fact]
    public void The_query_filters_by_pattern_and_contract_terms()
    {
        var listings = new List<JobListing>
        {
            Listing(title: ".NET Developer", description: "Fully remote role building APIs."),
            Listing(title: "Senior C# Engineer", description: "Hybrid, 2 days a week in the office.", location: "York"),
            Listing(title: "Azure Engineer", description: "6 month contract outside IR35.", location: "Bath"),
        };
        var roles = MarketAnalyzer.Analyze(listings, Now).Roles;

        Assert.Equal(".NET Developer", Assert.Single(new RoleQuery(Mode: WorkMode.Remote).Apply(roles)).Cluster.Title);
        Assert.Equal("Azure Engineer", Assert.Single(new RoleQuery(Contract: true, Ir35: Ir35.Outside).Apply(roles)).Cluster.Title);
        Assert.Equal(2, new RoleQuery(Contract: false).Apply(roles).Count());

        var summary = RoleSummary.From(Assert.Single(new RoleQuery(Mode: WorkMode.Hybrid).Apply(roles)));
        Assert.Equal("Hybrid", summary.WorkMode);
        Assert.Equal(2, summary.OfficeDays);
    }

    [Fact]
    public void Adverts_that_disagree_on_ir35_cancel_out()
    {
        var role = new RoleCluster
        {
            Key = "k",
            Listings = [Listing(description: "Contract outside IR35."), Listing(description: "Contract inside IR35.")],
        };
        Assert.Equal(Ir35.Unknown, role.Arrangement.Ir35);
        Assert.True(role.Arrangement.Contract);
    }
}
