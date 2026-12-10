using RoleRadar.Infrastructure.Ai;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Demo;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Infrastructure.Sources;
using Microsoft.EntityFrameworkCore;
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

        services.TryAddTimeProvider();
        services.AddHttpClient<ReedJobSource>(c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddHttpClient<AdzunaJobSource>(c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddSingleton<PostcodeCache>();
        services.AddHttpClient<PostcodeTowns>(c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddTransient<IJobSource>(sp => sp.GetRequiredService<ReedJobSource>());
        services.AddTransient<IJobSource>(sp => sp.GetRequiredService<AdzunaJobSource>());

        services.AddScoped<ListingStore>();
        services.AddScoped<IngestionService>();
        services.AddScoped<RoleEnricher>();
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
        await db.Database.EnsureCreatedAsync(ct);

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

    private static void TryAddTimeProvider(this IServiceCollection services)
    {
        if (services.All(d => d.ServiceType != typeof(TimeProvider)))
            services.AddSingleton(TimeProvider.System);
    }
}
