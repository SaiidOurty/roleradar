using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class CategoryTests
{
    // Adverts stored before categories have no search hint: they all came from .NET searches.
    [Theory]
    [InlineData("Senior .NET Developer", "Anything")]
    [InlineData("C# Engineer", "Anything")]
    [InlineData("Blazor Developer", "")]
    [InlineData("Software Engineer", "Build APIs in ASP.NET Core on Azure.")]
    [InlineData("Full Stack Developer", "React front end with a C# back end.")]
    [InlineData("Backend developer", "Snippet that never names the stack.")]
    [InlineData("Lead Software Engineer", "")]
    public void Dotnet_roles_stay_dotnet(string title, string description) =>
        Assert.Equal("dotnet", CategoryClassifier.Classify(Listing(title, description: description))?.Key);

    [Theory]
    [InlineData("Recruitment Consultant - Bristol Accountancy Perms", "Recruit .NET developers for our clients.")]
    [InlineData("CAD Technician", "AutoCAD and Revit drawings.")]
    [InlineData("Senior Revit Technician", "")]
    [InlineData("Sales Executive", "Sell our C# training courses.")]
    [InlineData("Cyber Security Recruitment Consultant", "")]
    [InlineData("Security Officer - Night Shifts", "")]
    [InlineData("Mechanical Engineer", "Design pumps and valves.")]
    [InlineData("Business Analyst", "Gather requirements for a Python platform.")]
    [InlineData("German Speaking Business Developer – Life Sciences", "")]
    [InlineData("CNC Miller - Programmer/Setter", "")]
    [InlineData("Technical Product Owner - Azure / Software Development", "")]
    public void Non_software_jobs_get_no_category(string title, string description) =>
        Assert.Null(CategoryClassifier.Classify(Listing(title, description: description)));

    [Theory]
    [InlineData("Python Software Engineer", "Django and PostgreSQL.", "python")]
    [InlineData("C++ Software Engineer (C++ / MFC) - Contract", "", "cpp")]
    [InlineData("iOS Software Engineer", "", "mobile")]
    [InlineData("React Native Developer", "", "mobile")]
    [InlineData("Android Developer (Kotlin)", "", "mobile")]
    [InlineData("Objective-C Developer", "", "mobile")]
    [InlineData("Kotlin Backend Developer", "Spring Boot microservices.", "java")]
    [InlineData("Senior Java Developer", "", "java")]
    [InlineData("Front-End Developer (Vue)", "", "javascript")]
    [InlineData("Node.js Engineer", "", "javascript")]
    [InlineData("Data Engineer (Python, Spark)", "", "data")]
    [InlineData("Power BI Developer", "", "data")]
    [InlineData("Machine Learning Engineer", "PyTorch and Python.", "ai")]
    [InlineData("AI Engineer (C# .NET)", "", "ai")]
    [InlineData("C#/Azure Developer - AI first role", "", "dotnet")]
    [InlineData("Penetration Tester", "", "security")]
    [InlineData("SOC Analyst", "", "security")]
    [InlineData("DevOps Engineer - Azure", "C# and .NET background helpful.", "cloud")]
    [InlineData("Site Reliability Engineer", "", "cloud")]
    [InlineData("Test Automation Engineer (C#)", "", "qa")]
    [InlineData("Golang Developer", "", "go")]
    [InlineData("Rust Engineer", "", "rust")]
    [InlineData("Embedded Software Engineer (Rust)", "", "rust")]
    [InlineData("Laravel Developer", "", "php")]
    [InlineData("Ruby on Rails Developer", "", "ruby")]
    [InlineData("Embedded Firmware Engineer", "", "cpp")]
    public void Titles_decide_the_category(string title, string description, string expected) =>
        Assert.Equal(expected, CategoryClassifier.Classify(title, description, hintKey: null)?.Key);

    [Fact]
    public void A_vague_title_follows_the_stack_in_the_snippet()
    {
        var category = CategoryClassifier.Classify("Senior Software Engineer", "Python, Django and AWS.", hintKey: "dotnet");
        Assert.Equal("python", category?.Key);
    }

    [Theory]
    [InlineData("Senior Dynamics 365 CE Developer", "platforms")]
    [InlineData("Salesforce Developer", "platforms")]
    [InlineData("ServiceNow Developer", "platforms")]
    [InlineData("Specialist - Power Platform & SharePoint Developer", "platforms")]
    [InlineData("Data Platform Engineer", "data")]
    [InlineData("Platform Engineer - Data Services", "cloud")]
    [InlineData("Security Test Engineer", "security")]
    public void More_title_cases(string title, string expected) =>
        Assert.Equal(expected, CategoryClassifier.Classify(title, "", hintKey: "cloud")?.Key);

    [Fact]
    public void A_field_word_that_is_not_a_software_job_gets_no_category() =>
        Assert.Null(CategoryClassifier.Classify("Fluid Dynamics Engineer", "CFD modelling of pumps.", hintKey: "platforms"));

    [Theory]
    [InlineData("data")]
    [InlineData("qa")]
    [InlineData("cloud")]
    [InlineData("mobile")]
    public void A_vague_title_found_by_a_field_search_is_general_software(string hint)
    {
        var match = CategoryClassifier.Match("Full Stack Developer", "Join a growing team building great products.", hint);
        Assert.Equal(Categories.GeneralKey, match?.Category.Key);
        Assert.Equal(CategoryReason.Unspecified, match?.Reason);
    }

    [Fact]
    public void A_vague_title_follows_a_field_the_advert_names_twice()
    {
        var match = CategoryClassifier.Match("Senior Software Engineer", "Own our Terraform modules and Kubernetes clusters.", "data");
        Assert.Equal("cloud", match?.Category.Key);
        Assert.Equal(CategoryReason.AdvertText, match?.Reason);
    }

    [Fact]
    public void A_stack_in_the_advert_beats_a_field()
    {
        var match = CategoryClassifier.Match("Software Engineer", "C# services on Kubernetes, deployed with Terraform.", "cloud");
        Assert.Equal("dotnet", match?.Category.Key);
    }

    [Fact]
    public void The_match_explains_itself_in_plain_words()
    {
        Assert.Equal("The job title mentions “C#”.", CategoryClassifier.Match("Senior C# Developer", "", null)!.Explain());
        Assert.Equal("The job title doesn't say, but the advert mentions “Python” and “Django”.",
            CategoryClassifier.Match("Software Engineer", "Python and Django APIs.", null)!.Explain());
        Assert.Contains("Ruby search", CategoryClassifier.Match("Lead Developer", "Great team.", "ruby")!.Explain());
    }

    [Fact]
    public void A_role_shows_the_skills_its_adverts_mention_most()
    {
        var role = new RoleCluster
        {
            Key = "k",
            Listings = [Listing("Software Engineer", description: "C# on Azure with SQL Server."), Listing("Software Engineer", description: "Azure functions.")],
        };
        Assert.Equal(["Azure", "SQL Server"], Insights.StackOf(role, Categories.Find(Categories.DotNetKey)!.Skills));
    }

    [Fact]
    public void A_vague_title_with_no_stack_follows_the_search_that_found_it()
    {
        var category = CategoryClassifier.Classify("Lead Software Engineer", "Great team, hybrid working.", hintKey: "ruby");
        Assert.Equal("ruby", category?.Key);
    }

    [Fact]
    public void Every_category_has_searches_terms_and_skills()
    {
        Assert.Equal(17, Categories.All.Count);
        Assert.All(Categories.All.Where(c => c.Key != Categories.GeneralKey), c =>
        {
            Assert.NotEmpty(c.Searches);
            Assert.NotEmpty(c.TitleTerms);
            Assert.NotEmpty(c.TextTerms);
        });
        Assert.All(Categories.All, c =>
        {
            Assert.NotEmpty(c.Skills);
            Assert.True(c.Skills.Select(s => s.Name).Distinct().Count() == c.Skills.Count, $"{c.Key} lists a skill twice");
        });
        Assert.Equal(Categories.All.Count, Categories.All.Select(c => c.Key).Distinct().Count());
    }

    [Fact]
    public void Roles_are_grouped_within_a_category_only()
    {
        var listings = new[]
        {
            Listing("Senior Python Developer", "Acme Recruitment", description: CloudPlatformAd),
            Listing("Senior .NET Developer", "Acme Recruitment", description: CloudPlatformAd),
        };

        var snapshot = MarketAnalyzer.Analyze(listings, Now);

        Assert.Equal(2, snapshot.Roles.Count);
        Assert.Equal(["dotnet", "python"], snapshot.Roles.Select(r => r.Cluster.Category).Order());
        Assert.Equal(1, snapshot.StatsFor("python").UniqueRoles);
        Assert.Equal(2, snapshot.Stats.UniqueRoles);
    }
}

public class PostcodeTests
{
    [Theory]
    [InlineData("M160TT", "M16 0TT")]
    [InlineData("ec3r 8ee", "EC3R 8EE")]
    [InlineData(" PE1 1BF ", "PE1 1BF")]
    public void Full_postcodes_are_normalised(string input, string expected)
    {
        Assert.True(UkPostcode.TryNormalise(input, out var postcode));
        Assert.Equal(expected, postcode);
    }

    [Theory]
    [InlineData("London")]
    [InlineData("M1")]
    [InlineData("Remote")]
    [InlineData("")]
    public void Towns_and_partial_codes_are_not_postcodes(string input) =>
        Assert.False(UkPostcode.TryNormalise(input, out _));
}

public class MultiLocationTests
{
    [Fact]
    public void One_advert_listed_under_several_towns_is_flagged_without_changing_the_score()
    {
        var single = Assert.Single(DuplicateClusterer.Cluster([Listing(location: "Leeds")]));
        var spread = Assert.Single(DuplicateClusterer.Cluster(
        [
            Listing(location: "Leeds"), Listing(location: "York"), Listing(location: "Hull"),
        ]));

        var flag = Assert.Single(SignalScorer.Score(spread, Now).Flags, f => f.Code == "multi-location");
        Assert.Contains("3 locations", flag.Message);
        Assert.Equal(3, spread.Locations.Count);
        Assert.Equal(SignalScorer.Score(single, Now).Score, SignalScorer.Score(spread, Now).Score);
    }
}
