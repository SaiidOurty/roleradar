using RoleRadar.Core;
using RoleRadar.Infrastructure.Ai;
using RoleRadar.Infrastructure.Companies;
using RoleRadar.Infrastructure.Contact;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Demo;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Infrastructure.Places;
using RoleRadar.Infrastructure.Sources;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace RoleRadar.Infrastructure;

public static class DependencyInjection
{
    /// <summary>The most one job-board call may take, retries and waits included.</summary>
    public static readonly TimeSpan JobBoardCallLimit = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Registers storage, job-board clients, ingestion and AI enrichment.
    /// A connection string starting with "Host=" selects PostgreSQL; anything else is SQLite.
    /// </summary>
    public static IServiceCollection AddRoleRadar(this IServiceCollection services, IConfiguration config, bool runIngestionWorker = true)
    {
        var connection = config.GetConnectionString("RoleRadar") ?? "Data Source=roleradar.db";
        services.AddDbContext<RoleRadarDbContext>(o =>
        {
            if (connection.TrimStart().StartsWith("Host=", StringComparison.OrdinalIgnoreCase))
                o.UseNpgsql(connection);
            else
                o.UseSqlite(connection);
        });

        // Every setting is checked at startup (see OptionsValidation): a bad value stops the app rather than misbehaving.
        services.AddValidatedOptions<RoleRadarOptions>(config, "RoleRadar", OptionsValidation.Problems);
        services.AddValidatedOptions<ReedOptions>(config, "Reed", OptionsValidation.Problems);
        services.AddValidatedOptions<AdzunaOptions>(config, "Adzuna", OptionsValidation.Problems);
        services.AddOptions<EmployerBoardOptions>().Bind(config.GetSection("EmployerBoards"));
        services.AddValidatedOptions<ClaudeOptions>(config, "Claude", OptionsValidation.Problems);
        services.AddValidatedOptions<CompaniesHouseOptions>(config, "CompaniesHouse", OptionsValidation.Problems);

        services.TryAddTimeProvider();
        // Job boards: transient failures are retried (RetryHandler), each attempt limited to 20 s. The client's own Timeout
        // covers the whole call, retries and waits included, so it is the outer bound: three attempts plus two waits.
        services.AddHttpClient<ReedJobSource>(c => c.Timeout = JobBoardCallLimit).AddHttpMessageHandler(() => new RetryHandler());
        services.AddHttpClient<AdzunaJobSource>(c => c.Timeout = JobBoardCallLimit).AddHttpMessageHandler(() => new RetryHandler());
        // Employers' own boards (round 4, PR 16): the same limits, named so their owners can see who is reading.
        services.AddSingleton<IReadOnlyList<EmployerBoard>>(_ => EmployerBoardList.Load());
        services.AddHttpClient<GreenhouseJobSource>(c =>
        {
            c.Timeout = JobBoardCallLimit;
            c.DefaultRequestHeaders.UserAgent.ParseAdd("RoleRadar/1.0 (+https://roleradar.uk)");
        }).AddHttpMessageHandler(() => new RetryHandler());
        // A plain browser-like name: reed.co.uk answers HEAD for its job pages without one too, but some edges refuse blank ones.
        services.AddHttpClient<AdvertPageChecker>(c =>
        {
            c.Timeout = TimeSpan.FromSeconds(15);
            c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; RoleRadar/1.0; +https://roleradar.uk)");
            // The ordinary Accept a browser sends for a page; nothing else is dressed up.
            c.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml");
        });
        services.AddHttpClient<CompaniesHouseClient>(c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddHttpClient<VisaSponsorClient>(c => c.Timeout = TimeSpan.FromMinutes(2));
        services.AddSingleton<PostcodeCache>();
        services.AddHttpClient<PostcodeTowns>(c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddHttpClient<PlaceSearchClient>(c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddHttpClient<PostcodeDistrictClient>(c => c.Timeout = TimeSpan.FromSeconds(10));
        services.AddSingleton(_ => PlaceReferenceData.Load());   // read once from the embedded files
        services.AddSingleton(_ => UkRegionsData.Load());        // the region outlines, for pay by region
        services.AddSingleton(_ => OverseasPlacesData.Load());   // the reviewed overseas places: adverts there are left out (#83)
        services.AddSingleton(_ => RoleRadar.Infrastructure.Employers.EmployerFactsData.Load());   // pay gap reports and Disability Confident (round 4, PR 19)
        services.AddTransient<IJobSource>(sp => sp.GetRequiredService<ReedJobSource>());
        services.AddTransient<IJobSource>(sp => sp.GetRequiredService<AdzunaJobSource>());
        services.AddTransient<IJobSource>(sp => sp.GetRequiredService<GreenhouseJobSource>());

        services.AddScoped<ListingStore>();
        services.AddScoped<IngestionService>();
        services.AddScoped<MarketHistoryService>();
        services.AddSingleton(sp => new JobTownMap(sp.GetRequiredService<PlaceReferenceData>().Districts));   // the /jobs/in towns (round 4, PR 07b)
        services.AddScoped<TownHistoryService>();
        services.AddScoped<CompanyCheckService>();
        services.AddScoped<AdvertDetailService>();
        services.AddScoped<AdvertPageCheckService>();
        services.AddScoped<VisaSponsorService>();
        services.AddScoped<PlaceLocationService>();
        services.AddSingleton(_ => PostcodeDistricts.Load());   // read once from the embedded file
        services.AddSingleton<VisitorLookupCache>();             // shared by every visitor
        services.AddSingleton<VisitorCallBudget>();
        services.AddScoped<VisitorLocationService>();
        services.AddScoped<VisitorKey>();   // the web app replaces it with the client's address for requests
        services.AddScoped<RoleEnricher>();
        services.AddSingleton<CvBulletRewriter>();
        services.AddScoped<SiteStatusService>();
        services.AddSingleton<SiteHealthService>();   // holds the reads in flight, shared by every request
        services.AddSingleton<IContactMailer, SmtpContactMailer>();   // the contact form (#188); settings read per message
        services.AddSingleton<MarketSnapshotService>();
        services.AddScoped<SavedSearchRoles>();
        // Without the warm-up there is nothing to wait for, so the app is ready at once (round 4, PR 08).
        services.AddSingleton(new StartupReadiness(ready: !runIngestionWorker));
        if (runIngestionWorker)
        {
            services.AddHostedService<IngestionWorker>();
            // Deliberately tied to runIngestionWorker: tests that turn off background work must not get a rebuild they didn't start.
            services.AddHostedService<SnapshotWarmUp>();   // the first snapshot without waiting for a poll or a visitor
        }
        return services;
    }

    /// <summary>
    /// Checks the settings, then creates the schema and, when no job board is configured, loads the demo dataset.
    /// The settings come first: a bad value must stop the app before it migrates or seeds the database.
    /// </summary>
    public static async Task InitialiseRoleRadarAsync(this IServiceProvider services, CancellationToken ct = default)
    {
        if (services.GetService<IAsyncStartupValidator>() is { } settings) await settings.ValidateAsync(ct);
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<RoleRadarDbContext>();
        var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("RoleRadar.Startup");
        await PrepareSchemaAsync(db, log, ct);

        var options = sp.GetRequiredService<IOptions<RoleRadarOptions>>().Value;
        var ingestion = sp.GetRequiredService<IngestionService>();
        var hasDemo = await db.Listings.AnyAsync(l => l.Source == Core.JobSource.Demo, ct);

        if (ingestion.AnySourceConfigured && hasDemo)
        {
            // Real data is on its way: remove the synthetic listings so they never mix.
            await db.Listings.Where(l => l.Source == Core.JobSource.Demo).ExecuteDeleteAsync(ct);
            log.LogInformation("Job board configured: removed demo data.");
        }
        else if (!ingestion.AnySourceConfigured && options.SeedDemoData && !await db.Listings.AnyAsync(ct))
        {
            db.Listings.AddRange(DemoData.Generate(sp.GetRequiredService<TimeProvider>().GetUtcNow()));
            await db.SaveChangesAsync(ct);
            log.LogInformation("No job board configured: loaded demo dataset.");
        }
    }

    /// <summary>
    /// PostgreSQL: apply migrations. A database created before migrations existed (by EnsureCreated)
    /// is baselined first: its tables already match InitialCreate, so that migration is recorded as applied.
    /// SQLite (local runs, tests): create straight from the model.
    /// </summary>
    private static async Task PrepareSchemaAsync(RoleRadarDbContext db, ILogger log, CancellationToken ct)
    {
        if (!db.Database.IsNpgsql())
        {
            await db.Database.EnsureCreatedAsync(ct);
            return;
        }

        var applied = await db.Database.GetAppliedMigrationsAsync(ct);
        if (!applied.Any() && await TableExistsAsync(db, "listings", ct))
        {
            var initial = db.Database.GetMigrations().First();
            var history = db.GetService<IHistoryRepository>();
            await db.Database.ExecuteSqlRawAsync(history.GetCreateIfNotExistsScript(), ct);
            await db.Database.ExecuteSqlRawAsync(
                history.GetInsertScript(new HistoryRow(initial, ProductInfo.GetVersion())), ct);
            log.LogInformation("Baselined existing database at migration {Migration}", initial);
        }

        await db.Database.MigrateAsync(ct);
    }

    private static async Task<bool> TableExistsAsync(RoleRadarDbContext db, string table, CancellationToken ct) =>
        await db.Database
            .SqlQuery<bool>($"SELECT EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema = current_schema() AND table_name = {table}) AS \"Value\"")
            .SingleAsync(ct);

    /// <summary>Binds a settings section and checks it when the app starts; every problem found is reported together.</summary>
    private static void AddValidatedOptions<T>(this IServiceCollection services, IConfiguration config, string section,
        Func<T, IEnumerable<string?>> problems) where T : class
    {
        services.AddOptions<T>().Bind(config.GetSection(section)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<T>>(new OptionsValidation.Validator<T>(problems));
    }

    private static void TryAddTimeProvider(this IServiceCollection services)
    {
        if (services.All(d => d.ServiceType != typeof(TimeProvider)))
            services.AddSingleton(TimeProvider.System);
    }
}
