using System.Text.Json;
using RoleRadar.Core;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace RoleRadar.Infrastructure.Data;

/// <summary>AI-generated explanation for one role cluster, cached so each role is only sent to Claude once.</summary>
public sealed class RoleInsight
{
    public string ClusterKey { get; set; } = "";
    public string LikelyEndClient { get; set; } = "";
    public string Sector { get; set; } = "";
    public string TechStack { get; set; } = "";
    public string Seniority { get; set; } = "";
    public string Summary { get; set; } = "";
    public string Concerns { get; set; } = "";
    public string Model { get; set; } = "";
    public DateTimeOffset GeneratedAt { get; set; }
}

/// <summary>How a fetch went: every search answered, some failed (what arrived was still stored), or nothing was stored.</summary>
public enum IngestionOutcome { Complete, Partial, Failed }

public sealed class IngestionRun
{
    public int Id { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public int Fetched { get; set; }
    public int Added { get; set; }
    public int Updated { get; set; }
    public string Sources { get; set; } = "";

    /// <summary>Failed when every search failed or the run itself stopped (storage failing, say); Partial when only some searches failed.</summary>
    public IngestionOutcome Outcome { get; set; }

    public int SearchesSucceeded { get; set; }

    /// <summary>Searches that failed, including those skipped once a board had failed several in a row.</summary>
    public int SearchesFailed { get; set; }

    /// <summary>Calls retried across the run's searches (see <see cref="Sources.RetryHandler"/>).</summary>
    public int Retries { get; set; }

    /// <summary>
    /// What went wrong, for the logs and the database only: failed searches as "board 'search': status" (never a URL or
    /// key), or the exception that stopped the run. Null for a complete run.
    /// </summary>
    public string? Error { get; set; }
}

public sealed class RoleRadarDbContext(DbContextOptions<RoleRadarDbContext> options) : DbContext(options), IDataProtectionKeyContext
{
    /// <summary>ASP.NET Core data-protection keys, so antiforgery tokens and circuits survive redeploys.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    public DbSet<JobListing> Listings => Set<JobListing>();
    public DbSet<RoleInsight> RoleInsights => Set<RoleInsight>();
    public DbSet<IngestionRun> IngestionRuns => Set<IngestionRun>();
    public DbSet<StepRun> StepRuns => Set<StepRun>();
    public DbSet<MarketDay> MarketDays => Set<MarketDay>();
    public DbSet<TownDay> TownDays => Set<TownDay>();
    public DbSet<TypeTownDay> TypeTownDays => Set<TypeTownDay>();
    public DbSet<CompanyRecord> Companies => Set<CompanyRecord>();
    public DbSet<VisaSponsor> VisaSponsors => Set<VisaSponsor>();
    public DbSet<RoleRadar.Infrastructure.Companies.VisaSponsorRead> VisaSponsorReads => Set<RoleRadar.Infrastructure.Companies.VisaSponsorRead>();
    public DbSet<Places.PlaceLocationRecord> PlaceLocations => Set<Places.PlaceLocationRecord>();

    /// <summary>
    /// SQLite (local runs, tests) has no date type, and EF can't translate DateTimeOffset comparisons there, which
    /// used to force loading whole tables to filter them. Stored as UTC ticks instead, dates compare as numbers in
    /// SQL. PostgreSQL keeps its native timestamptz: migrations are built against it and don't see this.
    /// </summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder c)
    {
        if (!Database.IsSqlite()) return;
        c.Properties<DateTimeOffset>().HaveConversion<UtcTicksConverter>();
        c.Properties<DateTimeOffset?>().HaveConversion<UtcTicksConverter>();
    }

    private sealed class UtcTicksConverter() : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTimeOffset, long>(
        v => v.UtcTicks, v => new DateTimeOffset(v, TimeSpan.Zero));

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<JobListing>(e =>
        {
            e.ToTable("listings");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.Source, x.ExternalId }).IsUnique();
            e.Property(x => x.Source).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.PosterType).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.ExternalId).HasMaxLength(64);
            e.Property(x => x.Title).HasMaxLength(300);
            e.Property(x => x.Company).HasMaxLength(200);
            e.Property(x => x.Location).HasMaxLength(200);
            e.Property(x => x.Description).HasMaxLength(1000);
            e.Property(x => x.Url).HasMaxLength(1000);
            e.Property(x => x.SearchCategory).HasMaxLength(32);
            e.Property(x => x.SalaryType).HasMaxLength(32);
            e.Property(x => x.ContractType).HasMaxLength(32);
            e.Property(x => x.ApplyUrl).HasMaxLength(1000);
            e.Property(x => x.TextSignals).HasMaxLength(300);
            e.Property(x => x.SkillNeeds).HasMaxLength(SkillNeeds.MaxStored);
            e.Property(x => x.Fingerprint).HasMaxLength(AdvertFingerprint.MaxStored);
            e.Property(x => x.SalaryMin).HasPrecision(12, 2);
            e.Property(x => x.SalaryMax).HasPrecision(12, 2);
            e.Ignore(x => x.HasDisclosedSalary);
            e.Ignore(x => x.SourceKey);
            e.Ignore(x => x.SalaryRange);
        });

        b.Entity<RoleInsight>(e =>
        {
            e.ToTable("role_insights");
            e.HasKey(x => x.ClusterKey);
            e.Property(x => x.ClusterKey).HasMaxLength(100);
        });

        b.Entity<CompanyRecord>(e =>
        {
            e.ToTable("company_checks");
            e.HasKey(x => x.PosterKey);
            e.Property(x => x.PosterKey).HasMaxLength(200);
            e.Property(x => x.Number).HasMaxLength(16);
            e.Property(x => x.Name).HasMaxLength(300);
            e.Property(x => x.Status).HasMaxLength(40);
            e.Property(x => x.Locality).HasMaxLength(120);
            e.Property(x => x.SicCodes).HasMaxLength(100);
        });

        b.Entity<VisaSponsor>(e =>
        {
            e.ToTable("visa_sponsors");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(300);
            e.Property(x => x.Name).HasMaxLength(400);
            e.Property(x => x.Town).HasMaxLength(120);
        });

        b.Entity<RoleRadar.Infrastructure.Companies.VisaSponsorRead>(e =>
        {
            e.ToTable("visa_sponsor_reads");
            e.HasKey(x => x.ListedOn);
        });

        // Round 4, PR 07b: one row per town per day with live roles, for the /jobs/in pages' index rule.
        b.Entity<TownDay>(e =>
        {
            e.ToTable("town_days");
            e.HasKey(x => new { x.Day, x.Town });
            e.Property(x => x.Town).HasMaxLength(64);
        });

        // Round 4, PR 07c: one row per job type per town per day with live roles, for the /jobs/{type}/in pages.
        b.Entity<TypeTownDay>(e =>
        {
            e.ToTable("type_town_days");
            e.HasKey(x => new { x.Day, x.Category, x.Town });
            e.Property(x => x.Category).HasMaxLength(32);
            e.Property(x => x.Town).HasMaxLength(64);
        });

        b.Entity<MarketDay>(e =>
        {
            e.ToTable("market_days");
            e.HasKey(x => new { x.Day, x.Category });
            e.Property(x => x.Category).HasMaxLength(32);
            e.Property(x => x.MedianSalary).HasPrecision(12, 2);
            e.Property(x => x.SalaryP25).HasPrecision(12, 2);
            e.Property(x => x.SalaryP75).HasPrecision(12, 2);
            e.Property(x => x.DayRateP25).HasPrecision(12, 2);
            e.Property(x => x.DayRateMedian).HasPrecision(12, 2);
            e.Property(x => x.DayRateP75).HasPrecision(12, 2);
            // Skill counts are only ever read whole, so they are kept as one JSON text column.
            e.Property(x => x.Skills)
                .HasConversion(
                    v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                    v => JsonSerializer.Deserialize<Dictionary<string, int>>(v, (JsonSerializerOptions?)null) ?? new())
                .Metadata.SetValueComparer(new ValueComparer<Dictionary<string, int>>(
                    (a, b) => a!.Count == b!.Count && !a.Except(b).Any(),
                    v => v.Aggregate(0, (h, kv) => HashCode.Combine(h, kv.Key, kv.Value)),
                    v => new Dictionary<string, int>(v)));
        });

        b.Entity<Places.PlaceLocationRecord>(e =>
        {
            e.ToTable("place_locations");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(Places.PlaceLocationRecord.MaxKeyLength);
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Outcome).HasConversion<string>().HasMaxLength(24);
            e.Property(x => x.Version).HasMaxLength(40);
            e.Ignore(x => x.Match);
        });

        b.Entity<IngestionRun>(e =>
        {
            e.ToTable("ingestion_runs");
            e.Property(x => x.Outcome).HasConversion<string>().HasMaxLength(16);
        });
        b.Entity<StepRun>(e =>
        {
            e.ToTable("step_runs");
            e.Property(x => x.Step).HasMaxLength(16);
            e.Property(x => x.Stopped).HasMaxLength(StepRun.StoppedMaxLength);
            e.HasIndex(x => new { x.Step, x.Id });
        });
        b.Entity<DataProtectionKey>(e => e.ToTable("data_protection_keys"));
    }
}
