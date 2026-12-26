using RoleRadar.Core;

namespace RoleRadar.Infrastructure.Demo;

/// <summary>
/// A small synthetic dataset that exercises every signal (multi-agency duplicates,
/// reposts, hidden salaries, a scam advert) so the app is explorable without API keys.
/// Every company is fictional (Microsoft's sample-company names), every listing has
/// Source = Demo and the UI shows a "demo data" banner while any are present.
/// </summary>
public static class DemoData
{
    private const string WoodgroveAd =
        "Woodgrove Bank is modernising its payments platform. You'll build ASP.NET Core APIs and Blazor " +
        "internal tools on Azure, working with SQL Server, Service Bus and Docker in a cross-functional squad.";

    private const string WoodgroveRewrite =
        "Our client, a household-name bank, is modernising its payments platform. You'll build ASP.NET Core APIs " +
        "and Blazor internal tools on Azure, working with SQL Server, Service Bus and Docker. Competitive package.";

    private const string GhostAd =
        "Exciting opportunity for a C# developer to join a fast-growing client. Work on greenfield projects " +
        "using the latest Microsoft stack. Great benefits and progression. Apply now to find out more.";

    public static IReadOnlyList<JobListing> Generate(DateTimeOffset now)
    {
        var list = new List<JobListing>();
        var id = 1000;

        JobListing Add(string title, string company, PosterType poster, string location, decimal? min, decimal? max,
            string description, int firstSeenDaysAgo, int lastSeenDaysAgo = 0)
        {
            var l = new JobListing
            {
                Source = JobSource.Demo,
                ExternalId = (id++).ToString(),
                Title = title,
                Company = company,
                PosterType = poster,
                Location = location,
                SalaryMin = min,
                SalaryMax = max,
                // The pay period a job board states with the figure, as Reed's details call gives it.
                SalaryType = (min ?? max) is { } pay ? (pay <= Pay.DayRateCeiling ? "per day" : "per annum") : null,
                Description = description,
                Url = "",
                FirstSeenAt = now.AddDays(-firstSeenDaysAgo),
                LastSeenAt = now.AddDays(-lastSeenDaysAgo),
                TimesSeen = Math.Max(1, (firstSeenDaysAgo - lastSeenDaysAgo) * 4),
            };
            list.Add(l);
            return l;
        }

        // 1. One real role, advertised directly and by three agencies with hidden salaries.
        Add("Senior .NET Developer", "Woodgrove Bank", PosterType.DirectEmployer, "London", 70_000, 80_000, WoodgroveAd, 6);
        Add("Senior C# Developer - Banking - Hybrid", "Northwind Talent", PosterType.Agency, "London", null, null, WoodgroveRewrite, 5);
        Add("Senior .NET Software Engineer (Payments)", "Bluefin Recruitment", PosterType.Agency, "City of London", null, null, WoodgroveRewrite, 4);
        Add("Snr .NET Developer - Azure", "Proseware Resourcing", PosterType.Agency, "London", 65_000, 85_000, WoodgroveRewrite, 2);

        // 2. A ghost-job pattern: the same vague advert re-posted every few weeks for months.
        Add("Mid-level C# Developer", "Evergreen Recruitment", PosterType.Agency, "Manchester", null, null, GhostAd, 84, 63);
        Add("Mid-level C# Developer", "Evergreen Recruitment", PosterType.Agency, "Manchester", null, null, GhostAd, 61, 40);
        Add("Mid-level C# Developer", "Evergreen Recruitment", PosterType.Agency, "Manchester", null, null, GhostAd, 38, 17);
        Add("Mid-level C# Developer", "Evergreen Recruitment", PosterType.Agency, "Manchester", null, null, GhostAd, 15);

        // 3. A clean, fresh junior role from a direct employer.
        Add("Junior .NET Developer", "Contoso Health", PosterType.DirectEmployer, "Peterborough", 30_000, 35_000,
            "Join our NHS-facing product team building patient booking services in C#, ASP.NET Core and Entity Framework. " +
            "Structured mentoring, pair programming and a clear path to mid-level.", 3)
            .SkillNeeds = "+C#;+Entity Framework;~Azure";   // as read from its full advert (#162)

        // 4. A scam advert.
        Add("Remote Junior Developer - No Experience Needed", "QuickHire Solutions", PosterType.Unknown, "Remote", null, null,
            "No experience needed! Earn £400 per day from home. Message our hiring manager on WhatsApp to start today. " +
            "A one-off training fee of £149 covers your laptop setup. Contact quickhire.jobs@gmail.com", 1);

        // 4b. A paid-training scheme (#167): sells a course with a "job guarantee".
        Add("Data Analyst Trainee", "Brightpath Career Academy", PosterType.DirectEmployer, "Leicester", 25_000, 40_000,
            "Start a new career in data. Complete our study programme with official certification and get a job, or get your " +
            "course fees back. Flexible payment options let you spread the cost of your training.", 2);

        // 5. Ordinary roles with disclosed salaries (also feed the salary estimator).
        Add("Blazor Developer", "Fabrikam Systems", PosterType.DirectEmployer, "Cambridge", 50_000, 60_000,
            "Build our Blazor Server field-service app used by 4,000 engineers. .NET 10, MudBlazor, PostgreSQL, Azure DevOps.", 9);
        Add(".NET Developer", "Tailspin Logistics", PosterType.DirectEmployer, "Milton Keynes", 45_000, 55_000,
            "Route-planning APIs in ASP.NET Core with SQL Server and RabbitMQ. Hybrid, two days a week in the office.", 12);
        Add("Mid .NET Developer", "Litware Recruitment", PosterType.Agency, "Leeds", 48_000, 55_000,
            "My client, an insurtech scale-up, needs a mid-level .NET developer for claims APIs on AWS. Hybrid in Leeds.", 4);
        Add("Mid-Level Software Engineer (C#)", "Adventure Works Cycles", PosterType.DirectEmployer, "Bristol", 45_000, 52_000,
            "E-commerce checkout services in C# with React front ends. CI/CD in GitHub Actions, containers on Kubernetes.", 10);
        Add("C# Developer", "Margie's Travel", PosterType.DirectEmployer, "Remote", 42_000, 50_000,
            "Booking engine integrations with airline APIs in .NET 8. Fully remote within the UK.", 20);
        Add("Senior C# Engineer", "Trey Research", PosterType.DirectEmployer, "Oxford", 68_000, 78_000,
            "Scientific data pipelines in C# and Python, Azure Functions and Cosmos DB. Hybrid in Oxford.", 8);
        Add("Senior .NET Developer", "Graphic Design Institute", PosterType.DirectEmployer, "Birmingham", 62_000, 70_000,
            "Lead development of our learning platform in ASP.NET Core and Blazor WebAssembly.", 14);
        Add("Lead .NET Engineer", "Wide World Importers", PosterType.DirectEmployer, "Nottingham", 80_000, 90_000,
            "Lead a team of six building warehouse management software in .NET and Angular.", 16);

        // More mid-level .NET roles, so the estimator has the ten similar roles it needs (Pay.MinimumSample).
        Add(".NET Developer", "Fourth Coffee", PosterType.DirectEmployer, "Sheffield", 44_000, 52_000,
            "Point-of-sale and loyalty services for 300 coffee shops, in ASP.NET Core with Azure SQL.", 6);
        Add("Mid-level .NET Developer", "Lucerne Publishing", PosterType.DirectEmployer, "Brighton", 47_000, 55_000,
            "Digital subscriptions platform for our magazines: C#, Razor Pages and Stripe billing.", 7);
        Add(".NET Developer", "Relecloud", PosterType.DirectEmployer, "Newcastle", 46_000, 54_000,
            "Telemetry ingestion for our satellite broadband network, written in .NET with Kafka and TimescaleDB.", 11);
        Add("Mid .NET Developer", "Humongous Insurance", PosterType.DirectEmployer, "Norwich", 45_000, 53_000,
            "Policy administration APIs in C#, moving a WCF estate to ASP.NET Core on AWS Lambda.", 13);
        Add(".NET Developer", "Lamna Healthcare", PosterType.DirectEmployer, "Cardiff", 43_000, 50_000,
            "Clinic scheduling and e-prescribing services in .NET, integrating with NHS Spine over FHIR.", 9);
        Add("Mid-level .NET Developer", "Southridge Video", PosterType.DirectEmployer, "Glasgow", 48_000, 56_000,
            "Video transcoding orchestration in C# with Azure Media workflows and Blob Storage.", 15);
        Add(".NET Developer", "VanArsdel", PosterType.DirectEmployer, "Edinburgh", 50_000, 58_000,
            "Retail pricing engine in .NET 10 with Redis caching and a React admin console.", 18);
        Add("Mid .NET Developer", "Datum Corporation", PosterType.DirectEmployer, "Southampton", 46_000, 55_000,
            "Survey analytics back end in C#, Dapper and PostgreSQL, with reports rendered in Blazor.", 19);

        // 6. A hidden-salary mid role that the estimator can price from the roles above.
        Add("Mid-level .NET Developer", "Coho Vineyard", PosterType.DirectEmployer, "Reading", null, null,
            "Help us rebuild our ordering platform in ASP.NET Core and Blazor. Salary: competitive.", 5);

        // 7. A contract role quoted as a day rate (excluded from salary estimates).
        Add(".NET Contractor - Outside IR35", "Alpine Ski Recruitment", PosterType.Agency, "Remote", 500, 550,
            "Six-month contract migrating a .NET Framework estate to .NET 10. Outside IR35.", 7);

        // 8. A role many people can't apply for: security clearance and nationality (fix prompt round 2, PR 3).
        Add(".NET Developer - SC Cleared", "Fabrikam Defence", PosterType.DirectEmployer, "Bristol", 55_000, 65_000,
            "Mission planning software in C# and WPF. Active SC clearance required; we can only consider sole UK nationals.", 6);

        return list;
    }
}
