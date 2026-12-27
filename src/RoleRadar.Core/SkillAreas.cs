namespace RoleRadar.Core;

/// <summary>A group of related skills, such as ".NET" holding C#, ASP.NET Core, Entity Framework and Blazor.</summary>
public sealed record SkillArea(string Name, IReadOnlyList<string> Skills);

/// <summary>
/// The one skills list, grouped by area (round 3, PR 05): the profile page offers every skill Role Radar reads under these
/// headings, and Insights can total an area ("any .NET skill") beside its one row per skill. Every name is a
/// <see cref="SkillNeeds.Vocabulary"/> name; skills in no listed area go under <see cref="OtherName"/>.
/// </summary>
public static class SkillAreas
{
    public const string OtherName = "Other";

    private static readonly SkillArea[] Listed =
    [
        new(".NET", ["C#", "ASP.NET Core", "Entity Framework", "Blazor", "MAUI / Xamarin", "WPF / WinForms"]),
        new("JavaScript & front end", ["JavaScript", "TypeScript", "React", "Angular", "Vue", "Node.js", "Next.js", "HTML / CSS", "Redux / state"]),
        new("Other languages", ["Java", "Python", "Go", "PHP", "Ruby", "Rust", "Kotlin", "Scala", "C++", "C / C++", "Swift / SwiftUI", "R"]),
        new("Data & SQL", ["SQL", "SQL Server", "PostgreSQL", "MySQL", "MongoDB / NoSQL", "Redis", "Power BI", "Tableau", "Excel", "Spark",
            "Databricks", "Snowflake", "dbt", "Airflow", "Azure Data Factory / Fabric", "pandas / NumPy", "Kafka / streaming"]),
        new("Cloud & DevOps", ["Azure", "AWS", "Google Cloud", "Docker", "Kubernetes", "Terraform / IaC", "CI/CD", "Ansible", "Linux",
            "Monitoring", "Git", "Scripting (Bash/PowerShell)"]),
        new("APIs & architecture", ["Web API / REST", "GraphQL", "gRPC", "Microservices", "Messaging"]),
        new("Testing", ["Unit testing", "Selenium", "Playwright", "Cypress", "API testing", "Performance testing", "Manual testing",
            "BDD / Cucumber", "ISTQB", "Mobile testing"]),
        new("AI & machine learning", ["AI / LLMs", "PyTorch", "TensorFlow", "MLOps", "NLP", "Computer vision", "RAG / vector search",
            "Hugging Face", "scikit-learn"]),
    ];

    /// <summary>Every area with its skills Role Radar reads, in a fixed order, then the rest under "Other" in name order.</summary>
    public static readonly IReadOnlyList<SkillArea> All = Build();

    /// <summary>The areas that make sense as a total ("any .NET skill"): every listed area, not "Other".</summary>
    public static IEnumerable<SkillArea> Totalled => All.Where(a => a.Name != OtherName);

    private static List<SkillArea> Build()
    {
        var known = SkillNeeds.Vocabulary.Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
        var areas = Listed.Select(a => a with { Skills = a.Skills.Where(known.Contains).ToList() }).Where(a => a.Skills.Count > 0).ToList();
        var placed = areas.SelectMany(a => a.Skills).ToHashSet(StringComparer.Ordinal);
        var rest = known.Where(n => !placed.Contains(n)).Order(StringComparer.OrdinalIgnoreCase).ToList();
        if (rest.Count > 0) areas.Add(new SkillArea(OtherName, rest));
        return areas;
    }

    /// <summary>The names listed under an area that Role Radar doesn't read: kept empty by a test.</summary>
    public static IEnumerable<string> Unknown() =>
        Listed.SelectMany(a => a.Skills).Where(n => !SkillNeeds.Vocabulary.Any(s => s.Name == n));
}
