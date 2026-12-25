using RoleRadar.Core;

namespace RoleRadar.Tests;

/// <summary>
/// Fix prompt round 2, PR 5: factory and lab quality jobs are kept out of QA &amp; testing. The adverts here are written
/// for the tests, shaped like the live ones of 25 Dec 2026.
/// </summary>
public class NonSoftwareQualityTests
{
    private static string? Category(string title, string snippet) => CategoryClassifier.Match(title, snippet, "software")?.Category.Key;

    [Theory]
    // reed-57703053: a busbar and switchgear manufacturer.
    [InlineData("QA Engineer", "Join a global leader in the design and manufacture of copper busbar systems and switchgear components. You will run quality control processes.")]
    // reed-57667839: aerospace design assurance.
    [InlineData("Quality Assurance Engineer", "An aerospace manufacturer needs design assurance support, checking engineering changes against Part 21J airworthiness requirements.")]
    // reed-57648103: a manufacturing quality team.
    [InlineData("Junior Quality Engineer", "Sector: Manufacturing & Engineering. Support the assembly and testing of specialist equipment, from inspection to non-conformance management.")]
    [InlineData("Supplier Quality Engineer", "")]
    [InlineData("Electronics Test Engineer", "Test PCB assemblies on the production line.")]
    [InlineData("Quality Engineer", "Quality engineer for a major highways construction project.")]
    public void A_factory_or_lab_quality_job_is_not_a_software_job(string title, string snippet) =>
        Assert.Null(Category(title, snippet));

    [Theory]
    [InlineData("QA Engineer", "Manual testing and growing test automation for our web app and its REST APIs, working in agile sprints.")]
    [InlineData("Software Quality Engineer", "Medical devices company: verify the software in our infusion pumps.")]   // software in the title wins
    [InlineData("Embedded Software Test Engineer", "Test firmware on automotive electronics.")]
    [InlineData("Test Automation Engineer", "Aerospace client.")]
    [InlineData("SDET", "")]
    [InlineData("Quality Engineer", "Electronics firm building a SaaS monitoring platform; write automated tests in Python.")]   // both: software wording keeps it
    public void A_software_testing_job_stays_in_qa(string title, string snippet) =>
        Assert.Equal(Categories.QaKey, Category(title, snippet));

    [Theory]
    [InlineData("Quality Engineer", "")]
    [InlineData("QA Engineer", "Our client, a market leader, is recruiting a QA engineer on a permanent basis.")]
    public void With_nothing_either_way_it_stays_in_qa(string title, string snippet) =>
        Assert.Equal(Categories.QaKey, Category(title, snippet));

    [Fact]
    public void Data_centres_are_not_software_wording()
    {
        // "the booming data centre sector" sells busbars; it doesn't make the job a data job.
        Assert.True(NonSoftwareQuality.Is("QA Engineer", "Busbar systems for the booming data centre sector."));
    }

    [Fact]
    public void Other_categories_are_left_alone()
    {
        // The rule only applies to QA & testing: an electronics firm's C# developer is still a .NET job.
        Assert.Equal(Categories.DotNetKey, Category("C# Developer", "Electronics manufacturer building test rigs."));
    }
}
