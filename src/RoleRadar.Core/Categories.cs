using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>A skill recognised in advert titles and snippets.</summary>
public sealed record Skill(string Name, Regex Pattern);

/// <summary>
/// One area of the tech job market. Role families (security, data, DevOps...) are defined by the
/// job title; language categories by the stack. Terms are written in <see cref="Text.Canonicalise"/>
/// form: ".NET" is "dotnet", "C#" is "csharp", "C++" is "cpp".
/// </summary>
public sealed record JobCategory(
    string Key,
    string Name,
    bool IsRoleFamily,
    IReadOnlyList<string> Searches,
    IReadOnlyList<string> TitleTerms,
    IReadOnlyList<string> TextTerms,
    IReadOnlyList<Skill> Skills);

public static class Categories
{
    public const string DefaultKey = "dotnet";

    private static Skill S(string name, string pattern) =>
        new(name, new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled));

    // Shared skills used by several categories.
    private static readonly Skill Azure = S("Azure", @"\bazure\b");
    private static readonly Skill Aws = S("AWS", @"\baws\b|amazon web services");
    private static readonly Skill Gcp = S("Google Cloud", @"\bgcp\b|google cloud");
    private static readonly Skill Docker = S("Docker", @"\bdocker\b|\bcontaineris");
    private static readonly Skill Kubernetes = S("Kubernetes", @"\bkubernetes\b|\bk8s\b|\baks\b|\beks\b|\bgke\b");
    private static readonly Skill CiCd = S("CI/CD", @"\bci ?/ ?cd\b|github actions|azure pipelines|\bjenkins\b|gitlab ci");
    private static readonly Skill Terraform = S("Terraform / IaC", @"\bterraform\b|\bbicep\b|infrastructure as code|\bpulumi\b|cloudformation");
    private static readonly Skill Sql = S("SQL", @"\bsql\b|\bt-?sql\b|\bmssql\b");
    private static readonly Skill Postgres = S("PostgreSQL", @"\bpostgres(ql)?\b");
    private static readonly Skill MySql = S("MySQL", @"\bmysql\b|\bmariadb\b");
    private static readonly Skill NoSql = S("MongoDB / NoSQL", @"\bmongo(db)?\b|\bnosql\b|\bcosmos ?db\b|\bdynamodb\b");
    private static readonly Skill Redis = S("Redis", @"\bredis\b");
    private static readonly Skill Messaging = S("Messaging", @"\brabbitmq\b|\bkafka\b|service bus|\bmasstransit\b|\bsqs\b");
    private static readonly Skill Microservices = S("Microservices", @"\bmicro-?services?\b");
    private static readonly Skill Rest = S("Web API / REST", @"\bweb ?apis?\b|\brest(ful)?\b|\bgraphql\b");
    private static readonly Skill React = S("React", @"\breact(\.?js)?\b");
    private static readonly Skill Angular = S("Angular", @"\bangular(js)?\b");
    private static readonly Skill Vue = S("Vue", @"\bvue(\.?js)?\b");
    private static readonly Skill TypeScript = S("TypeScript", @"\btypescript\b");
    private static readonly Skill Ai = S("AI / LLMs", @"\bllms?\b|\bgenerative ai\b|\bgen ?ai\b|\bopenai\b|\bmachine learning\b|\bai\b");
    private static readonly Skill Testing = S("Unit testing", @"\bunit test|\btdd\b|\bxunit\b|\bnunit\b|\bjunit\b|\bpytest\b|\bjest\b");
    private static readonly Skill Linux = S("Linux", @"\blinux\b|\bunix\b");
    private static readonly Skill Python = S("Python", @"\bpython\b");

    /// <summary>
    /// Every category, in tie-break order: role families before languages, the more specific family
    /// first ("Penetration Tester" is security, not testing; "Data Engineer (Python)" is data).
    /// </summary>
    public static readonly IReadOnlyList<JobCategory> All =
    [
        new("security", "Cyber security", true,
            ["Cyber security", "Security engineer", "SOC analyst", "Penetration tester"],
            ["cyber", "cybersecurity", "security engineer", "security analyst", "security architect", "security consultant",
             "security operations", "security specialist", "security manager", "soc", "soc analyst", "penetration", "pen tester",
             "pentester", "ethical hacker", "infosec", "information security", "application security", "appsec", "devsecops",
             "grc", "vulnerability", "threat", "incident response", "iam engineer", "identity and access"],
            [],
            [S("SIEM / Splunk", @"\bsiem\b|\bsplunk\b|\bsentinel\b|\bqradar\b"), S("Penetration testing", @"\bpen(etration)? ?test"),
             S("Incident response", @"incident response|\bdfir\b"), S("ISO 27001", @"\biso ?27001\b"), S("NIST", @"\bnist\b"),
             S("Certifications (CISSP, CISM...)", @"\bcissp\b|\bcism\b|\bcrest\b|\boscp\b|\bceh\b|security\+"),
             S("Cloud security", @"cloud security|\bcspm\b"), S("Identity / IAM", @"\biam\b|identity and access|\bokta\b|entra id|active directory"),
             S("Security clearance", @"\bsc clearance\b|\bdv clearance\b|security clearance|\bsc cleared\b|\bdv cleared\b"),
             S("Vulnerability management", @"vulnerability|\bnessus\b|\bqualys\b"), S("Firewalls / networks", @"\bfirewall|\bpalo alto\b|\bfortinet\b|\bnetwork security\b"),
             Azure, Aws, Python, Linux]),

        new("ai", "AI & machine learning", true,
            ["Machine learning engineer", "AI engineer", "MLOps engineer"],
            ["machine learning", "ml engineer", "ml ops", "mlops", "ai engineer", "ai developer", "ai software engineer", "ai ml",
             "artificial intelligence", "llm", "llms", "genai", "gen ai", "generative ai", "nlp", "computer vision", "deep learning",
             "applied scientist", "ai architect", "ai researcher", "research scientist", "prompt engineer"],
            [],
            [S("LLMs / generative AI", @"\bllms?\b|\bgenerative ai\b|\bgen ?ai\b|\bopenai\b|\bclaude\b|\bgpt"), S("PyTorch", @"\bpytorch\b"),
             S("TensorFlow", @"\btensorflow\b|\bkeras\b"), S("scikit-learn", @"\bscikit|\bsklearn\b"), S("NLP", @"\bnlp\b|natural language"),
             S("Computer vision", @"computer vision|\bopencv\b"), S("RAG / vector search", @"\brag\b|retrieval.augmented|vector (database|search|store)|embeddings"),
             S("MLOps", @"\bmlops\b|\bmlflow\b|\bkubeflow\b|\bsagemaker\b|vertex ai|azure ml"), S("Hugging Face", @"hugging ?face|transformers"),
             Python, Aws, Azure, Gcp, Kubernetes]),

        new("data", "Data", true,
            ["Data engineer", "Data analyst", "Data scientist", "BI developer"],
            ["data engineer", "data engineering", "data analyst", "data analytics", "data scientist", "data science", "analytics engineer",
             "bi developer", "bi engineer", "bi analyst", "power bi", "business intelligence", "data architect", "data platform",
             "etl", "database developer", "database administrator", "dba", "sql developer", "data warehouse", "snowflake", "databricks",
             "data modeller", "data modeler", "insight analyst", "reporting analyst"],
            [],
            [Sql, Python, S("Power BI", @"power ?bi\b"), S("Tableau", @"\btableau\b"), S("Spark", @"\bspark\b|\bpyspark\b"),
             S("Databricks", @"\bdatabricks\b"), S("Snowflake", @"\bsnowflake\b"), S("dbt", @"\bdbt\b"), S("Airflow", @"\bairflow\b"),
             S("Azure Data Factory / Fabric", @"data factory|\badf\b|microsoft fabric|synapse"), S("Excel", @"\bexcel\b"), S("R", @"\bR\b|\brstudio\b"),
             S("Kafka / streaming", @"\bkafka\b|\bstreaming\b|\bkinesis\b"), Azure, Aws, Gcp]),

        new("cloud", "Cloud & DevOps", true,
            ["DevOps engineer", "Cloud engineer", "Platform engineer", "Site reliability engineer"],
            ["devops", "sre", "site reliability", "platform engineer", "platform engineering", "cloud engineer", "cloud architect",
             "cloud developer", "cloud infrastructure", "infrastructure engineer", "kubernetes", "aws engineer", "azure engineer",
             "gcp engineer", "build engineer", "release engineer", "terraform", "cloud ops", "cloudops"],
            [],
            [Aws, Azure, Gcp, Kubernetes, Docker, Terraform, CiCd, Linux, S("Ansible", @"\bansible\b"), S("Monitoring", @"\bprometheus\b|\bgrafana\b|\bdatadog\b|\bnew relic\b|observability"),
             S("Scripting (Bash/PowerShell)", @"\bbash\b|\bpowershell\b|\bshell script"), Python, S("Go", @"\bgolang\b|\bgo\b(?= |,|/)")]),

        new("qa", "QA & testing", true,
            ["Test automation engineer", "QA engineer", "Software tester"],
            ["test", "tester", "testing", "qa", "quality assurance", "sdet", "test automation", "automation tester", "test engineer",
             "test analyst", "test lead", "quality engineer"],
            [],
            [S("Selenium", @"\bselenium\b"), S("Playwright", @"\bplaywright\b"), S("Cypress", @"\bcypress\b"), S("API testing", @"\bpostman\b|api test|rest ?assured"),
             S("Performance testing", @"performance test|load test|\bjmeter\b|\bk6\b|\bgatling\b"), S("BDD / Cucumber", @"\bbdd\b|\bcucumber\b|\bspecflow\b|\bgherkin\b"),
             S("ISTQB", @"\bistqb\b"), S("Manual testing", @"manual test"), S("Mobile testing", @"\bappium\b|mobile test"),
             S("Java", @"\bjava\b"), S("C#", @"\bc#|\.net\b"), Python, S("JavaScript / TypeScript", @"\bjavascript\b|\btypescript\b"), CiCd]),

        new("mobile", "Mobile", true,
            ["iOS developer", "Android developer", "Mobile developer", "Flutter developer", "React Native developer"],
            ["ios", "android", "swift", "swiftui", "objective c", "react native", "flutter", "dart", "mobile developer", "mobile engineer",
             "mobile software engineer", "mobile app", "mobile application"],
            ["ios", "android", "swift", "swiftui", "react native", "flutter", "kotlin multiplatform"],
            [S("Swift / SwiftUI", @"\bswift(ui)?\b"), S("Kotlin", @"\bkotlin\b"), S("Jetpack Compose", @"jetpack compose|\bcompose\b"),
             S("React Native", @"react native"), S("Flutter / Dart", @"\bflutter\b|\bdart\b"), S("Objective-C", @"objective-?c"),
             S("Xamarin / MAUI", @"\bxamarin\b|\bmaui\b"), S("Firebase", @"\bfirebase\b"), S("App Store / Play", @"app store|play store|google play"),
             Rest, CiCd, TypeScript]),

        new("dotnet", ".NET / C#", false,
            [".NET developer", "C# developer", "Blazor developer"],
            ["dotnet", "csharp", "aspdotnet", "blazor", "maui", "xamarin", "fsharp", "wpf", "umbraco"],
            ["dotnet", "csharp", "aspdotnet", "blazor", "entity framework", "wpf"],
            [Azure, Aws, S("SQL Server", @"\bsql server\b|\bmssql\b|\bt-?sql\b"), Postgres, S("Entity Framework", @"\bentity framework\b|\bef core\b"),
             React, Angular, Vue, TypeScript, S("Blazor", @"\bblazor\b"), S("ASP.NET Core", @"\basp\.?net\b"), Rest, Microservices,
             Docker, Kubernetes, CiCd, Terraform, Messaging, Redis, NoSql, S("MAUI / Xamarin", @"\bmaui\b|\bxamarin\b"),
             S("WPF / WinForms", @"\bwpf\b|\bwin ?forms\b"), Testing, Ai]),

        new("java", "Java & JVM", false,
            ["Java developer", "Spring Boot developer", "Scala developer"],
            ["java", "spring", "spring boot", "springboot", "scala", "kotlin", "jvm", "groovy", "j2ee", "jee"],
            ["java", "spring boot", "springboot", "scala", "kotlin", "jvm", "hibernate"],
            [S("Spring / Spring Boot", @"\bspring\b"), S("Hibernate / JPA", @"\bhibernate\b|\bjpa\b"), S("Kotlin", @"\bkotlin\b"), S("Scala", @"\bscala\b"),
             Microservices, Rest, Messaging, Sql, Postgres, NoSql, Aws, Azure, Gcp, Docker, Kubernetes, CiCd, React, Angular, Testing,
             S("Maven / Gradle", @"\bmaven\b|\bgradle\b")]),

        new("python", "Python", false,
            ["Python developer", "Django developer"],
            ["python", "django", "flask", "fastapi"],
            ["python", "django", "flask", "fastapi"],
            [S("Django", @"\bdjango\b"), S("Flask", @"\bflask\b"), S("FastAPI", @"\bfastapi\b"), S("pandas / NumPy", @"\bpandas\b|\bnumpy\b"),
             Rest, Sql, Postgres, NoSql, Aws, Azure, Gcp, Docker, Kubernetes, CiCd, React, Ai, Testing, Linux, Messaging]),

        new("javascript", "JavaScript & front end", false,
            ["JavaScript developer", "React developer", "Node.js developer", "Front end developer", "Angular developer"],
            ["javascript", "typescript", "react", "reactjs", "angular", "angularjs", "vue", "vuejs", "nodejs", "nextjs",
             "frontend", "front end", "ui developer", "ui engineer", "svelte", "ember"],
            ["javascript", "typescript", "react", "angular", "vuejs", "nodejs", "nextjs"],
            [React, Angular, Vue, TypeScript, S("Node.js", @"\bnode(\.?js)?\b"), S("Next.js", @"\bnext\.?js\b"), S("HTML / CSS", @"\bhtml5?\b|\bcss3?\b|\bsass\b|\btailwind\b"),
             S("GraphQL", @"\bgraphql\b"), S("Redux / state", @"\bredux\b|\bzustand\b|\bngrx\b"), S("Accessibility", @"accessibility|\bwcag\b|\ba11y\b"),
             Rest, Aws, Azure, Docker, CiCd, Testing, NoSql, Postgres]),

        new("go", "Go", false,
            // Not "Go developer": Reed matches the word "go" anywhere and returns hundreds of unrelated jobs.
            ["Golang developer"],
            ["golang", "go developer", "go engineer", "go software engineer", "go backend", "backend go"],
            ["golang"],
            [Microservices, Rest, S("gRPC", @"\bgrpc\b"), Kubernetes, Docker, Aws, Gcp, Postgres, Messaging, Terraform, Linux, CiCd]),

        new("rust", "Rust", false,
            ["Rust developer"],
            ["rust"],
            ["rust"],
            [S("Systems programming", @"systems programming|low.latency|embedded"), S("WebAssembly", @"webassembly|\bwasm\b"), S("Blockchain", @"blockchain|\bweb3\b|solana|crypto"),
             S("C++", @"c\+\+"), Linux, Aws, Docker, Kubernetes, Postgres]),

        new("php", "PHP", false,
            ["PHP developer", "Laravel developer"],
            ["php", "laravel", "symfony", "wordpress", "magento", "drupal"],
            ["php", "laravel", "symfony", "wordpress", "magento", "drupal"],
            [S("Laravel", @"\blaravel\b"), S("Symfony", @"\bsymfony\b"), S("WordPress", @"\bwordpress\b"), S("Magento", @"\bmagento\b"), S("Drupal", @"\bdrupal\b"),
             MySql, Vue, React, S("JavaScript", @"\bjavascript\b"), Rest, Aws, Docker, Testing]),

        new("ruby", "Ruby", false,
            ["Ruby developer", "Ruby on Rails developer"],
            ["ruby", "rails", "ruby on rails", "ror"],
            ["ruby", "rails"],
            [S("Rails", @"\brails\b"), Postgres, MySql, Redis, React, S("JavaScript", @"\bjavascript\b"), Rest, Aws, Docker, Testing, S("Sidekiq", @"\bsidekiq\b")]),

        new("cpp", "C & C++", false,
            ["C++ developer", "Embedded software engineer"],
            ["cpp", "c developer", "c programmer", "c engineer", "c software engineer", "embedded", "firmware", "qt developer", "unreal"],
            ["cpp", "embedded c", "firmware", "rtos"],
            [S("Embedded / firmware", @"\bembedded\b|\bfirmware\b"), S("RTOS", @"\brtos\b|freertos|zephyr"), S("Linux", @"\blinux\b"), S("Qt", @"\bqt\b"),
             S("Low latency / HFT", @"low.latency|high.frequency|\bhft\b"), S("Modern C++ (11/17/20)", @"c\+\+ ?(11|14|17|20|23)"), S("STL / Boost", @"\bstl\b|\bboost\b"),
             S("Multithreading", @"multi-?thread|concurren"), S("Unreal / games", @"\bunreal\b|game engine"), Python, S("CUDA / GPU", @"\bcuda\b|\bgpu\b")]),
    ];

    private static readonly Dictionary<string, JobCategory> ByKey = All.ToDictionary(c => c.Key, StringComparer.OrdinalIgnoreCase);

    public static JobCategory Default => ByKey[DefaultKey];

    /// <summary>The order people expect to see them in: .NET first, then languages, then job families.</summary>
    public static readonly IReadOnlyList<JobCategory> ForDisplay =
        All.OrderBy(c => c.Key == DefaultKey ? 0 : c.IsRoleFamily ? 2 : 1).ToList();

    public static JobCategory? Find(string? key) =>
        key is not null && ByKey.TryGetValue(key, out var c) ? c : null;

    /// <summary>Every skill of every category, once each by name, for "all categories" views.</summary>
    public static readonly IReadOnlyList<Skill> AllSkills =
        All.SelectMany(c => c.Skills).DistinctBy(s => s.Name).ToList();
}

/// <summary>
/// Puts each advert in one category. The title decides when it names a role family or a stack;
/// otherwise the advert snippet's stack does; otherwise the search that found it.
/// Adverts that aren't software roles (recruiters, CAD technicians, sales) get no category and are dropped.
/// </summary>
public static class CategoryClassifier
{
    private const double RoleFamilyInTitle = 8, StackInTitle = 4, HintBonus = 0.5;
    private const int MaxTextTerms = 3;

    private static readonly string[] Excluded =
    [
        "recruitment", "recruiter", "talent acquisition", "resourcer", "teacher", "teaching", "lecturer", "tutor", "trainer", "sales",
        "account manager", "account executive", "business development", "business developer", "technician", "business analyst", "project manager",
        "programme manager", "scrum master", "delivery manager", "service desk", "helpdesk", "help desk", "it support",
        "support analyst", "security officer", "security guard", "receptionist", "estimator", "surveyor",
    ];

    /// <summary>Titles that are software roles even when they don't name a stack ("Lead Software Engineer").</summary>
    private static readonly string[] SoftwareTitle =
    [
        "developer", "developers", "programmer", "software", "fullstack", "full stack", "backend", "back end",
        "solution architect", "solutions architect", "technical architect", "tech lead", "technical lead", "web engineer",
    ];

    public static JobCategory? Classify(JobListing listing) =>
        Classify(listing.Title, listing.Description, listing.SearchCategory ?? Categories.DefaultKey);

    public static JobCategory? Classify(string title, string description, string? hintKey)
    {
        var t = Padded(title);
        if (Excluded.Any(term => t.Contains($" {term} ", StringComparison.Ordinal))) return null;
        var d = Padded(description);

        JobCategory? best = null;
        double bestScore = 0;
        var titleNamesCategory = false;
        foreach (var c in Categories.All)
        {
            double score = 0;
            if (c.TitleTerms.Any(term => t.Contains($" {term} ", StringComparison.Ordinal)))
            {
                score += c.IsRoleFamily ? RoleFamilyInTitle : StackInTitle;
                titleNamesCategory = true;
            }
            score += Math.Min(MaxTextTerms, c.TextTerms.Count(term => d.Contains($" {term} ", StringComparison.Ordinal)));
            if (score > 0 && string.Equals(c.Key, hintKey, StringComparison.OrdinalIgnoreCase)) score += HintBonus;
            if (score > bestScore) (best, bestScore) = (c, score);
        }

        if (titleNamesCategory) return best;
        // A vague title must at least be a software job; then the snippet's stack, else the search, decides.
        if (!SoftwareTitle.Any(term => t.Contains($" {term} ", StringComparison.Ordinal))) return null;
        return best ?? Categories.Find(hintKey);
    }

    private static string Padded(string? text) => $" {Text.Canonicalise(text)} ";
}
