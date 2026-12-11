using RoleRadar.Infrastructure.Ai;
using RoleRadar.Infrastructure.Companies;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Demo;
using RoleRadar.Infrastructure.Ingestion;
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

        services.Configure<RoleRadarOptions>(config.GetSection("RoleRadar"));
        services.Configure<ReedOptions>(config.GetSection("Reed"));
        services.Configure<AdzunaOptions>(config.GetSection("Adzuna"));
        services.Configure<ClaudeOptions>(config.GetSection("Claude"));
        services.Configure<CompaniesHouseOptions>(config.GetSection("CompaniesHouse"));

        services.TryAddTimeProvider();
        services.AddHttpClient<ReedJobSource>(c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddHttpClient<AdzunaJobSource>(c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddHttpClient<CompaniesHouseClient>(c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddHttpClient<VisaSponsorClient>(c => c.Timeout = TimeSpan.FromMinutes(2));
        services.AddSingleton<PostcodeCache>();
        services.AddHttpClient<PostcodeTowns>(c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddTransient<IJobSource>(sp => sp.GetRequiredService<ReedJobSource>());
        services.AddTransient<IJobSource>(sp => sp.GetRequiredService<AdzunaJobSource>());

        services.AddScoped<ListingStore>();
        services.AddScoped<IngestionService>();
        services.AddScoped<MarketHistoryService>();
        services.AddScoped<CompanyCheckService>();
        services.AddScoped<AdvertDetailService>();
        services.AddScoped<VisaSponsorService>();
        services.AddScoped<RoleEnricher>();
        services.AddScoped<SiteStatusService>();
        services.AddSingleton<MarketSnapshotService>();
        if (runIngestionWorker) services.AddHostedService<IngestionWorker>();
        return services;
    }

    /// <summary>Creates the schema and, when no job board is configured, loads the demo dataset.</summary>
    public static async Task InitialiseRoleRadarAsync(this IServiceProvider services, CancellationToken ct = default)
    {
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

    private static void TryAddTimeProvider(this IServiceCollection services)
    {
        if (services.All(d => d.ServiceType != typeof(TimeProvider)))
            services.AddSingleton(TimeProvider.System);
    }
}
