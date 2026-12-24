using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// #162 (Feature 1a): which skills an advert says are essential and which are nice to have, read from the wording around
/// them. The adverts below are short paraphrases of six real adverts that were dropped only after reading them in full,
/// because a skill the title didn't show was essential.
/// </summary>
public class SkillNeedsTests
{
    private static Dictionary<string, SkillNeed> Read(params string[] lines) =>
        SkillNeeds.Read(string.Join('\n', lines)).ToDictionary(x => x.Skill, x => x.Need);

    private static void Essential(Dictionary<string, SkillNeed> read, params string[] skills) =>
        Assert.All(skills, s => Assert.Equal(SkillNeed.Essential, Assert.Contains(s, (IDictionary<string, SkillNeed>)read)));

    private static void Nice(Dictionary<string, SkillNeed> read, params string[] skills) =>
        Assert.All(skills, s => Assert.Equal(SkillNeed.NiceToHave, Assert.Contains(s, (IDictionary<string, SkillNeed>)read)));

    [Fact]
    public void A_salesforce_support_role_lists_salesforce_as_essential_and_web_skills_as_nice_to_have()
    {
        var read = Read(
            "We are a growing GovTech company and you will translate requirements into technical solutions.",
            "Is this you?",
            "Essential Requirements:",
            "- Proven Salesforce configuration and development experience.",
            "- Hands-on with Apex, LWC, Process Builder and Flow.",
            "- Experience configuring AWS or Azure.",
            "Desired Attributes:",
            "- Web skills including HTML, JavaScript and CSS.",
            "Equal Opportunities Statement");

        Essential(read, "Salesforce", "Apex / LWC", "AWS", "Azure");
        Nice(read, "HTML / CSS", "JavaScript");
        Assert.DoesNotContain("Power Automate", read.Keys);   // "Flow" here is Salesforce Flow, not Power Automate
    }

    [Fact]
    public void A_hardware_software_role_lists_wpf_and_cpp_as_essential()
    {
        var read = Read(
            "Requirements for the Software Engineer include:",
            "- A degree in Computer Science or similar.",
            "- Industrial experience in C# using WPF and MVVM.",
            "- Other languages such as LabView, C+C++.",
            "A competitive salary will be offered.");

        Essential(read, "C#", "WPF / WinForms", "C++");
    }

    [Fact]
    public void A_defence_contract_lists_cpp_as_essential_and_the_non_essential_section_as_nice_to_have()
    {
        var read = Read(
            "Skillset/experience required:",
            "- Proficient in C# / C++",
            "- Knowledge of Windows and Linux",
            "Non-essential",
            "- Web services development (JavaScript, Node JS or similar)",
            "Overview of department:",
            "- The team builds Python tooling for simulation.");

        Essential(read, "C#", "C++", "Linux");
        Nice(read, "JavaScript", "Node.js");
        Assert.DoesNotContain("Python", read.Keys);   // a section about the department, not a requirement
    }

    [Fact]
    public void A_power_bi_test_analyst_lists_power_bi_as_essential_and_ignores_the_contract_details()
    {
        var read = Read(
            "Key Skills & Experience Required",
            "- Strong SQL skills for data validation",
            "- Power BI testing, including reports and DAX",
            "Contract details:",
            "- Role: Test Analyst (Python)");

        Essential(read, "SQL", "Power BI");
        Assert.DoesNotContain("Python", read.Keys);
    }

    [Fact]
    public void A_finance_data_analyst_lists_power_bi_sap_and_excel_as_essential_and_an_advantageous_skill_as_nice()
    {
        var read = Read(
            "What you'll need to succeed",
            "- Strong Power BI capability, including DAX",
            "- Experience working with SAP datasets",
            "- Advanced Excel skills",
            "- Exposure to Power Automate would be highly advantageous",
            "What you'll get in return",
            "- Training in Python if you want it");

        Essential(read, "Power BI", "SAP / ABAP", "Excel");
        Nice(read, "Power Automate");
        Assert.DoesNotContain("Python", read.Keys);
    }

    [Fact]
    public void A_data_analyst_lists_python_as_essential_and_skips_a_skill_the_advert_says_isnt_required()
    {
        var read = Read(
            "You'll need:",
            "- Working knowledge of SQL.",
            "- Practical Python experience for data cleaning.",
            "You don't need to be a data scientist, and machine learning experience isn't required.",
            "What's on Offer?",
            "- Hybrid working");

        Essential(read, "SQL", "Python");
        Assert.DoesNotContain("AI / LLMs", read.Keys);
    }

    [Theory]
    [InlineData("Must have strong Kotlin experience", SkillNeed.Essential)]
    [InlineData("Kotlin experience is essential", SkillNeed.Essential)]
    [InlineData("Kotlin would be a bonus", SkillNeed.NiceToHave)]
    [InlineData("Ideally you will know Kotlin", SkillNeed.NiceToHave)]
    public void Wording_on_the_line_itself_counts_outside_a_requirements_section(string line, SkillNeed need) =>
        Assert.Equal(need, Read("About the role", line)["Kotlin"]);

    [Theory]
    [InlineData("Skills & Experience")]
    [InlineData("What you'll bring")]
    [InlineData("Who you are")]
    [InlineData("What we're looking for")]
    [InlineData("About you")]
    public void Common_requirement_headings_start_an_essential_section(string heading) =>
        Assert.Equal(SkillNeed.Essential, Read("The role", heading, "- Strong Kotlin experience")["Kotlin"]);

    [Fact]
    public void A_pay_line_mentioning_a_bonus_doesnt_make_its_skills_nice_to_have()
    {
        var read = Read("Senior Kotlin Developer | Leeds | £70,000 + bonus + benefits", "What you'll bring", "- Strong Kotlin experience");

        Essential(read, "Kotlin");
    }

    [Fact]
    public void A_label_at_the_start_of_a_line_sets_the_section_for_the_lines_after_it()
    {
        var read = Read("Nice to have: any of these", "- Kotlin", "- Rust", "Why join? A friendly team using Python.");

        Nice(read, "Kotlin", "Rust");
        Assert.DoesNotContain("Python", read.Keys);
    }

    [Fact]
    public void The_same_skill_under_two_category_names_is_listed_once()
    {
        var read = Read("Requirements:", "- Daily use of AI coding tools such as Claude", "- JavaScript and TypeScript", "- C# / .NET");

        Assert.Equal(["AI / LLMs", "C#", "JavaScript", "TypeScript"], read.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Skills_only_mentioned_in_the_company_blurb_or_duties_are_neither_essential_nor_nice()
    {
        var read = Read(
            "About us",
            "We build our platform in Python and Kubernetes.",
            "Responsibilities:",
            "- Maintain our Java services");

        Assert.Empty(read);
    }

    [Fact]
    public void Ordinary_words_dont_count_as_skills()
    {
        var read = Read("Requirements:", "- Willing to go the extra mile", "- Comfortable with a fast flow of work");

        Assert.DoesNotContain("Go", read.Keys);
        Assert.DoesNotContain("Power Automate", read.Keys);
    }

    [Fact]
    public void A_skill_that_is_essential_anywhere_stays_essential()
    {
        var read = Read("Essential:", "- SQL", "Desirable:", "- SQL tuning and Python");

        Essential(read, "SQL");
        Nice(read, "Python");
    }

    [Fact]
    public void Codes_round_trip_and_empty_means_read_but_nothing_found()
    {
        var needs = SkillNeeds.Read("Essential:\n- C# and SQL\nDesirable:\n- Azure");
        var stored = SkillNeeds.Store(needs);

        Assert.Equal(needs.OrderBy(x => x.Skill), SkillNeeds.Parse(stored).OrderBy(x => x.Skill));
        Assert.Equal("", SkillNeeds.Store([]));
        Assert.Empty(SkillNeeds.Parse(null));
    }

    [Fact]
    public void Storage_never_outgrows_its_column_and_drops_nice_to_have_skills_first()
    {
        var asks = Enumerable.Range(0, 120).Select(i => new SkillAsk($"Skill {i:000}", i < 60 ? SkillNeed.Essential : SkillNeed.NiceToHave));

        var stored = SkillNeeds.Store(asks);

        Assert.InRange(stored.Length, 1, SkillNeeds.MaxStored);
        Assert.All(SkillNeeds.Parse(stored), a => Assert.Matches(@"^Skill \d{3}$", a.Skill));   // whole codes only
        Assert.Equal(60, SkillNeeds.Parse(stored).Count(a => a.Need == SkillNeed.Essential));
    }

    [Fact]
    public void A_role_lists_a_skill_as_essential_when_any_of_its_adverts_does()
    {
        var a = Listing("Data Analyst");
        a.SkillNeeds = "+SQL;~Python";
        var b = Listing("Data Analyst", company: "Other Recruitment");
        b.SkillNeeds = "+Python;~Azure";
        var role = Cluster(a, b);

        var skills = SkillNeeds.For(role);

        Assert.Equal(["Python", "SQL"], skills.Essential.Order());
        Assert.Equal(["Azure"], skills.NiceToHave);
    }
}
