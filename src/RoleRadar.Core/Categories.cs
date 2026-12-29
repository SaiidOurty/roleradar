using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>A skill recognised in advert titles and snippets.</summary>
public sealed record Skill(string Name, Regex Pattern)
{
    public bool IsMentionedIn(JobListing listing) => Pattern.IsMatch(listing.Title) || Pattern.IsMatch(listing.Description);

    /// <summary>How many of the role's adverts mention the skill.</summary>
    public int AdvertsMentioning(RoleCluster role) => role.Listings.Count(IsMentionedIn);

    public bool IsMentionedBy(RoleCluster role) => role.Listings.Any(IsMentionedIn);
}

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
    /// <summary>
    /// .NET's key, for internal uses only: adverts stored before categories came from .NET searches, and .NET comes first
    /// in lists. Not a default for pages or links: a link without a category means all of UK tech (#100).
    /// </summary>
    public const string DotNetKey = "dotnet";

    /// <summary>Stands for every category together, in links, the API and market history.</summary>
    public const string AllKey = "all";
    public const string GeneralKey = "software";

    /// <summary>Software testing; factory and lab quality jobs are kept out of it (<see cref="NonSoftwareQuality"/>).</summary>
    public const string QaKey = "qa";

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
    // One skill per thing (round 3, PR 05): every category uses these rather than its own copy under another name.
    private static readonly Skill CSharp = S("C#", @"\bc#|\.net\b");
    private static readonly Skill JavaScript = S("JavaScript", @"\bjavascript\b");
    private static readonly Skill Maui = S("MAUI / Xamarin", @"\bmaui\b|\bxamarin\b");

    /// <summary>
    /// Building with AI or machine learning (round 3, PR 05). Not a bare "AI": "use AI to improve productivity" or
    /// "AI-assisted tools" ask nothing of the job, so only work with models counts: LLMs, generative AI, machine learning,
    /// RAG, AI engineering or building AI features, agents and models.
    /// </summary>
    private static readonly Skill Ai = S("AI / LLMs",
        @"\bllms?\b|\blarge language models?\b|\bgenerative ai\b|\bgen ?ai\b|\bopenai\b|\banthropic\b|\bmachine learning\b|\bai ?/ ?ml\b|\bml ?/ ?ai\b"
        + @"|\bai (?:engineer|engineers|engineering|developer|developers|models?|agents?|agentic|features?|products?|pipelines?|platforms?|systems?|applications?|integrations?)\b"
        + @"|\b(?:build|building|built|develop|developing|integrate|integrating|deploy|deploying) (?:with )?(?:ai|llm|ml)\b|\bagentic\b|\bprompt engineering\b"
        + @"|\bretrieval[- ]augmented\b|\brag pipelines?\b|\blangchain\b|\bdeep learning\b|\bgpt-?\d|\bclaude\b");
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
            ["cyber", "cybersecurity", "security test", "security testing", "security engineer", "security analyst", "security architect", "security consultant",
             "security operations", "security specialist", "security manager", "soc", "soc analyst", "penetration", "pen tester",
             "pentester", "ethical hacker", "infosec", "information security", "application security", "appsec", "devsecops",
             "grc", "vulnerability", "threat", "incident response", "iam engineer", "identity and access"],
            ["siem", "soc", "penetration testing", "pen testing", "vulnerability", "vulnerabilities", "incident response", "iso 27001", "threat", "cissp", "firewall", "firewalls", "security operations", "zero trust"],
            [S("SIEM / Splunk", @"\bsiem\b|\bsplunk\b|\bsentinel\b|\bqradar\b"), S("Penetration testing", @"\bpen(etration)? ?test"),
             S("Incident response", @"incident response|\bdfir\b"), S("ISO 27001", @"\biso ?27001\b"), S("NIST", @"\bnist\b"),
             S("Certifications (CISSP, CISM...)", @"\bcissp\b|\bcism\b|\bcrest\b|\boscp\b|\bceh\b|security\+"),
             S("Cloud security", @"cloud security|\bcspm\b"), S("Identity / IAM", @"\biam\b|identity and access|\bokta\b|entra id|active directory"),
             S("Vulnerability management", @"vulnerability|\bnessus\b|\bqualys\b"), S("Firewalls / networks", @"\bfirewall|\bpalo alto\b|\bfortinet\b|\bnetwork security\b"),
             Azure, Aws, Python, Linux]),

        new("ai", "AI & machine learning", true,
            ["Machine learning engineer", "AI engineer", "MLOps engineer"],
            ["machine learning", "ml engineer", "ml ops", "mlops", "ai engineer", "ai developer", "ai software engineer", "ai ml",
             "artificial intelligence", "llm", "llms", "genai", "gen ai", "generative ai", "nlp", "computer vision", "deep learning",
             "applied scientist", "ai architect", "ai researcher", "research scientist", "prompt engineer"],
            ["machine learning", "llm", "llms", "pytorch", "tensorflow", "generative ai", "genai", "nlp", "computer vision", "rag", "deep learning", "mlops"],
            [Ai, S("PyTorch", @"\bpytorch\b"),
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
            ["power bi", "etl", "data pipeline", "data pipelines", "databricks", "snowflake", "dbt", "airflow", "data warehouse", "data warehousing", "tableau", "spark", "pyspark", "data modelling"],
            [Sql, Python, S("Power BI", @"power ?bi\b"), S("Tableau", @"\btableau\b"), S("Spark", @"\bspark\b|\bpyspark\b"),
             S("Databricks", @"\bdatabricks\b"), S("Snowflake", @"\bsnowflake\b"), S("dbt", @"\bdbt\b"), S("Airflow", @"\bairflow\b"),
             S("Azure Data Factory / Fabric", @"data factory|\badf\b|microsoft fabric|synapse"), S("Excel", @"\bexcel\b"), S("R", @"(?-i:\bR\b)(?!\s*&)|\brstudio\b"),
             S("Kafka / streaming", @"\bkafka\b|\bstreaming\b|\bkinesis\b"), Azure, Aws, Gcp]),

        new("cloud", "Cloud & DevOps", true,
            ["DevOps engineer", "Cloud engineer", "Platform engineer", "Site reliability engineer"],
            ["devops", "sre", "site reliability", "platform engineer", "platform engineering", "cloud engineer", "cloud architect",
             "cloud developer", "cloud infrastructure", "infrastructure engineer", "kubernetes", "aws engineer", "azure engineer",
             "gcp engineer", "build engineer", "release engineer", "terraform", "cloud ops", "cloudops"],
            ["terraform", "kubernetes", "devops", "ci cd", "infrastructure as code", "ansible", "helm", "sre", "observability", "aks", "eks"],
            [Aws, Azure, Gcp, Kubernetes, Docker, Terraform, CiCd, Linux, S("Ansible", @"\bansible\b"), S("Monitoring", @"\bprometheus\b|\bgrafana\b|\bdatadog\b|\bnew relic\b|observability"),
             S("Scripting (Bash/PowerShell)", @"\bbash\b|\bpowershell\b|\bshell script"), Python, S("Go", @"\bgolang\b|\bgo\b(?= |,|/)")]),

        new(QaKey, "QA & testing", true,
            ["Test automation engineer", "QA engineer", "Software tester"],
            ["test", "tester", "testing", "qa", "quality assurance", "sdet", "test automation", "automation tester", "test engineer",
             "test analyst", "test lead", "quality engineer"],
            ["selenium", "playwright", "cypress", "test automation", "automated testing", "manual testing", "istqb", "test cases", "test plans", "regression testing"],
            [S("Selenium", @"\bselenium\b"), S("Playwright", @"\bplaywright\b"), S("Cypress", @"\bcypress\b"), S("API testing", @"\bpostman\b|api test|rest ?assured"),
             S("Performance testing", @"performance test|load test|\bjmeter\b|\bk6\b|\bgatling\b"), S("BDD / Cucumber", @"\bbdd\b|\bcucumber\b|\bspecflow\b|\bgherkin\b"),
             S("ISTQB", @"\bistqb\b"), S("Manual testing", @"manual test"), S("Mobile testing", @"\bappium\b|mobile test"),
             S("Java", @"\bjava\b"), CSharp, Python, JavaScript, TypeScript, CiCd,
             S("Git", @"\bgit\b|\bgithub\b(?! actions)|\bgitlab\b(?! ci)|\bbitbucket\b")]),

        new("mobile", "Mobile", true,
            ["iOS developer", "Android developer", "Mobile developer", "Flutter developer", "React Native developer"],
            ["ios", "android", "swift", "swiftui", "objective c", "react native", "flutter", "dart", "mobile developer", "mobile engineer",
             "mobile software engineer", "mobile app", "mobile application"],
            ["ios", "android", "swift", "swiftui", "react native", "flutter", "kotlin multiplatform"],
            [S("Swift / SwiftUI", @"\bswift(ui)?\b"), S("Kotlin", @"\bkotlin\b"), S("Jetpack Compose", @"jetpack compose|\bcompose\b"),
             S("React Native", @"react native"), S("Flutter / Dart", @"\bflutter\b|\bdart\b"), S("Objective-C", @"objective-?c"),
             Maui, S("Firebase", @"\bfirebase\b"), S("App Store / Play", @"app store|play store|google play"),
             Rest, CiCd, TypeScript]),

        // Listed before .NET so "Dynamics 365 C# Developer" counts as Dynamics work.
        new("platforms", "CRM & low-code", false,
            ["Salesforce developer", "Dynamics 365 developer", "Power Platform developer", "ServiceNow developer"],
            ["salesforce", "sfdc", "apex developer", "dynamics 365", "dynamics crm", "dynamics ce", "d365", "business central",
             "power platform", "power apps", "powerapps", "power automate", "sharepoint", "servicenow", "hubspot developer",
             "sap developer", "abap", "outsystems", "mendix", "pega", "appian"],
            ["salesforce", "apex", "dynamics 365", "d365", "power platform", "power apps", "powerapps", "sharepoint", "servicenow", "abap"],
            [S("Salesforce", @"\bsalesforce\b|\bsfdc\b"), S("Apex / LWC", @"\bapex\b|lightning web|\blwc\b"), S("Dynamics 365", @"dynamics ?365|\bd365\b|dynamics crm"),
             S("Power Apps", @"power ?apps"), S("Power Automate", @"power automate|\bflow\b"), S("Dataverse", @"\bdataverse\b"), S("SharePoint", @"\bsharepoint\b"),
             S("ServiceNow", @"\bservicenow\b"), S("SAP / ABAP", @"\bsap\b|\babap\b"), CSharp, JavaScript,
             Azure, Rest, Sql]),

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

        // "Go (Golang)", not "Go": the name is link text, and search tools flag a link that just says "Go" (#134).
        new("go", "Go (Golang)", false,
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
             MySql, Vue, React, JavaScript, Rest, Aws, Docker, Testing]),

        new("ruby", "Ruby", false,
            ["Ruby developer", "Ruby on Rails developer"],
            ["ruby", "rails", "ruby on rails", "ror"],
            ["ruby", "rails"],
            [S("Rails", @"\brails\b"), Postgres, MySql, Redis, React, JavaScript, Rest, Aws, Docker, Testing, S("Sidekiq", @"\bsidekiq\b")]),

        new("cpp", "C & C++", false,
            ["C++ developer", "Embedded software engineer"],
            ["cpp", "c developer", "c programmer", "c engineer", "c software engineer", "embedded", "firmware", "qt developer", "unreal"],
            ["cpp", "embedded c", "firmware", "rtos"],
            [S("Embedded / firmware", @"\bembedded\b|\bfirmware\b"), S("RTOS", @"\brtos\b|freertos|zephyr"), S("Linux", @"\blinux\b"), S("Qt", @"\bqt\b"),
             S("Low latency / HFT", @"low.latency|high.frequency|\bhft\b"), S("Modern C++ (11/17/20)", @"c\+\+ ?(11|14|17|20|23)"), S("STL / Boost", @"\bstl\b|\bboost\b"),
             S("Multithreading", @"multi-?thread|concurren"), S("Unreal / games", @"\bunreal\b|game engine"), Python, S("CUDA / GPU", @"\bcuda\b|\bgpu\b")]),

        // Never searched for: software jobs whose title and snippet name no stack or field end up here,
        // rather than being guessed into one. Its skills are the languages, to show what they do ask for.
        new(GeneralKey, "General software", false,
            [],
            [],
            [],
            [CSharp, S("Java", @"\bjava\b"), Python, JavaScript, TypeScript,
             S("Go", @"\bgolang\b"), S("C / C++", @"c\+\+|\bembedded c\b"), S("PHP", @"\bphp\b"), S("Ruby", @"\bruby\b"), S("Rust", @"\brust\b"),
             React, Angular, Sql, Azure, Aws, Gcp, Docker, Kubernetes, CiCd, Microservices, Ai, Testing]),
    ];

    private static readonly Dictionary<string, JobCategory> ByKey = All.ToDictionary(c => c.Key, StringComparer.OrdinalIgnoreCase);

    /// <summary>Where software jobs that name no stack or field go.</summary>
    public static JobCategory General => ByKey[GeneralKey];

    /// <summary>The order people expect to see them in: .NET first, then languages, then job families, then general.</summary>
    public static readonly IReadOnlyList<JobCategory> ForDisplay =
        All.OrderBy(c => c.Key == DotNetKey ? 0 : c.Key == GeneralKey ? 3 : c.IsRoleFamily ? 2 : 1).ToList();

    public static JobCategory? Find(string? key) =>
        key is not null && ByKey.TryGetValue(key, out var c) ? c : null;

    /// <summary>
    /// The language each stack category is built on (round 4, PR 11). Its skill list leaves the language out, since every
    /// advert in the category asks for it, so this says which skill "belongs" to which stack.
    /// </summary>
    private static readonly Dictionary<string, string[]> Languages = new()
    {
        [DotNetKey] = ["C#"], ["java"] = ["Java"], ["python"] = ["Python"], ["javascript"] = ["JavaScript"],
        ["go"] = ["Go"], ["rust"] = ["Rust"], ["php"] = ["PHP"], ["ruby"] = ["Ruby"], ["cpp"] = ["C++", "C / C++"],
    };

    /// <summary>
    /// Whether a skill is another stack's language and not one of this category's own skills: C++ in a .NET advert
    /// (round 4, PR 11). TypeScript stays in .NET, which lists it; job families (data, cloud) keep every language.
    /// </summary>
    public static bool BelongsElsewhere(string skill, JobCategory category) =>
        Languages.ContainsKey(category.Key)
        && !Languages[category.Key].Contains(skill)
        && category.Skills.All(s => s.Name != skill)
        && Languages.Any(l => l.Key != category.Key && l.Value.Contains(skill));

    /// <summary>Every skill of every category, once each by name, for "all categories" views.</summary>
    public static readonly IReadOnlyList<Skill> AllSkills =
        All.SelectMany(c => c.Skills).DistinctBy(s => s.Name).ToList();
}

/// <summary>Why an advert landed in its category.</summary>
public enum CategoryReason
{
    /// <summary>The title names the field or the stack ("Data Engineer", "Senior Java Developer").</summary>
    Title,
    /// <summary>The title is vague ("Senior Software Engineer") but the advert text names the stack or field.</summary>
    AdvertText,
    /// <summary>Nothing names a stack; the language search that found the advert decides.</summary>
    Search,
    /// <summary>A software job that names no stack or field at all.</summary>
    Unspecified,
}

public sealed record CategoryMatch(JobCategory Category, CategoryReason Reason, IReadOnlyList<string> Evidence)
{
    /// <summary>A sentence for the role page saying why the role is in this category.</summary>
    public string Explain() => Reason switch
    {
        CategoryReason.Title => $"The job title mentions {Join(Evidence)}.",
        CategoryReason.AdvertText => $"The job title doesn't say, but the advert mentions {Join(Evidence)}.",
        CategoryReason.Search => $"Neither the title nor the advert snippet names a stack. It came up in a {Category.Name} search.",
        _ => "Neither the title nor the advert snippet names a language or specialism.",
    };

    private static string Join(IReadOnlyList<string> terms)
    {
        var shown = terms.Select(CategoryClassifier.Display).Distinct().Select(t => $"“{t}”").ToList();
        return shown.Count switch
        {
            0 => "it",
            1 => shown[0],
            _ => string.Join(", ", shown.SkipLast(1)) + " and " + shown[^1],
        };
    }
}

/// <summary>
/// Puts each advert in one category, from the strongest evidence to the weakest:
/// <list type="number">
/// <item>The title: a field beats a language ("AI Engineer (C#)" is AI), and between fields the one named first wins
/// ("Data Platform Engineer" is data).</item>
/// <item>A vague title ("Lead Software Engineer") follows the stack named in the advert snippet, or a field the snippet
/// names at least twice (Terraform and Kubernetes: cloud).</item>
/// <item>Failing that, a language search that found it (Reed matched ".NET" in the full advert we don't store).
/// A field search is not trusted for this: "Data engineer" also returns plain "Full Stack Developer" adverts.</item>
/// <item>Otherwise it is general software.</item>
/// </list>
/// Adverts that aren't software jobs (recruiters, CAD technicians, sales) get no category and are dropped.
/// </summary>
public static class CategoryClassifier
{
    private const int FieldTextHitsNeeded = 2;

    /// <summary>Fields whose advert-text terms name a stack outright ("iOS", "Swift"), so one mention is enough.</summary>
    private static readonly HashSet<string> StackLikeFields = ["mobile"];

    private static readonly string[] Excluded =
    [
        "recruitment", "recruiter", "talent acquisition", "resourcer", "teacher", "teaching", "lecturer", "tutor", "trainer", "sales",
        "account manager", "account executive", "business development", "business developer", "technician", "business analyst", "project manager",
        "programme manager", "scrum master", "delivery manager", "service desk", "helpdesk", "help desk", "it support",
        "support analyst", "security officer", "security guard", "receptionist", "estimator", "surveyor",
        "product owner", "product manager", "cnc", "machinist", "setter", "toolmaker", "welder", "fitter",
    ];

    /// <summary>Titles that are software roles even when they don't name a stack ("Lead Software Engineer").</summary>
    private static readonly string[] SoftwareTitle =
    [
        "developer", "developers", "programmer", "software", "fullstack", "full stack", "backend", "back end",
        "solution architect", "solutions architect", "technical architect", "tech lead", "technical lead", "web engineer",
    ];

    public static JobCategory? Classify(JobListing listing) => Match(listing)?.Category;

    public static JobCategory? Classify(string title, string description, string? hintKey) =>
        Match(title, description, hintKey)?.Category;

    /// <summary>Adverts stored before categories have no search: they all came from .NET searches.</summary>
    public static CategoryMatch? Match(JobListing listing) =>
        Match(listing.Title, listing.Description, listing.SearchCategory ?? Categories.DotNetKey);

    public static CategoryMatch? Match(string title, string description, string? hintKey)
    {
        var t = Padded(title);
        if (Excluded.Any(term => Has(t, term))) return null;
        var d = Padded(description);
        bool IsHint(JobCategory c) => string.Equals(c.Key, hintKey, StringComparison.OrdinalIgnoreCase);

        // 1. The title names a field or a stack.
        var named = Categories.All
            .Select((c, order) => (Category: c, Order: order, Hit: FirstHit(t, c.TitleTerms)))
            .Where(x => x.Hit is not null)
            .ToList();
        if (named.Count > 0)
        {
            var best = named
                .OrderByDescending(x => x.Category.IsRoleFamily)
                .ThenBy(x => x.Category.IsRoleFamily ? x.Hit!.Value.Position : 0)
                .ThenByDescending(x => Math.Min(3, TextHits(d, x.Category).Count))
                .ThenByDescending(x => IsHint(x.Category))
                .ThenBy(x => x.Order)
                .First();
            // "Quality Engineer" at a busbar maker isn't software testing (fix prompt round 2, PR 5).
            if (best.Category.Key == Categories.QaKey && NonSoftwareQuality.Is(title, description)) return null;
            return new(best.Category, CategoryReason.Title, [best.Hit!.Value.Term]);
        }

        // Past here the title is vague, so it must at least be a software job.
        if (!SoftwareTitle.Any(term => Has(t, term))) return null;

        // 2. The advert text names a stack, or names a field more than once. A stack beats a field.
        var evidence = Categories.All
            .Select((c, order) => (Category: c, Order: order, Hits: TextHits(d, c), StackLike: IsStackLike(c)))
            .Where(x => x.Hits.Count >= (x.StackLike ? 1 : FieldTextHitsNeeded))
            .OrderByDescending(x => x.StackLike)
            .ThenByDescending(x => Math.Min(3, x.Hits.Count))
            .ThenByDescending(x => IsHint(x.Category))
            .ThenBy(x => x.Order)
            .FirstOrDefault();
        if (evidence.Category is not null) return new(evidence.Category, CategoryReason.AdvertText, evidence.Hits);

        // 3. A language search found it, so the full advert names that language.
        if (Categories.Find(hintKey) is { IsRoleFamily: false } hinted && hinted.Key != Categories.GeneralKey)
            return new(hinted, CategoryReason.Search, []);

        // 4. A software job with nothing more to go on.
        return new(Categories.General, CategoryReason.Unspecified, []);
    }

    /// <summary>The readable form of a canonical term: "csharp" is "C#".</summary>
    public static string Display(string term) => term switch
    {
        "dotnet" => ".NET",
        "csharp" => "C#",
        "fsharp" => "F#",
        "aspdotnet" => "ASP.NET",
        "cpp" => "C++",
        "nodejs" => "Node.js",
        "vuejs" => "Vue.js",
        "nextjs" => "Next.js",
        "ci cd" => "CI/CD",
        "javascript" => "JavaScript",
        "typescript" => "TypeScript",
        "swiftui" => "SwiftUI",
        "pytorch" => "PyTorch",
        "tensorflow" => "TensorFlow",
        "pyspark" => "PySpark",
        "powerapps" or "power apps" => "Power Apps",
        "servicenow" => "ServiceNow",
        "sharepoint" => "SharePoint",
        "power bi" => "Power BI",
        "devops" => "DevOps",
        _ when Acronyms.Contains(term) => term.ToUpperInvariant(),
        _ => string.Join(' ', term.Split(' ').Select(w => Acronyms.Contains(w) ? w.ToUpperInvariant() : char.ToUpperInvariant(w[0]) + w[1..])),
    };

    private static readonly HashSet<string> Acronyms =
        ["ai", "ml", "bi", "qa", "sql", "aws", "gcp", "ios", "php", "soc", "siem", "etl", "dbt", "sre", "llm", "llms", "nlp", "rag",
         "grc", "iam", "sdet", "jvm", "ror", "rtos", "iso", "cissp", "istqb", "d365", "sap", "abap", "apex", "cd", "ci", "genai"];

    private static bool IsStackLike(JobCategory c) => !c.IsRoleFamily || StackLikeFields.Contains(c.Key);

    private static (string Term, int Position)? FirstHit(string padded, IReadOnlyList<string> terms)
    {
        (string Term, int Position)? first = null;
        foreach (var term in terms)
        {
            var at = padded.IndexOf($" {term} ", StringComparison.Ordinal);
            if (at >= 0 && (first is null || at < first.Value.Position)) first = (term, at);
        }
        return first;
    }

    private static List<string> TextHits(string padded, JobCategory c) => c.TextTerms.Where(term => Has(padded, term)).ToList();

    private static bool Has(string padded, string term) => padded.Contains($" {term} ", StringComparison.Ordinal);

    private static string Padded(string? text) => $" {Text.Canonicalise(text)} ";
}
