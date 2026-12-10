using RoleRadar.Core;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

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

public sealed class IngestionRun
{
    public int Id { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public int Fetched { get; set; }
    public int Added { get; set; }
    public int Updated { get; set; }
    public string Sources { get; set; } = "";
    public string? Error { get; set; }
}

public sealed class RoleRadarDbContext(DbContextOptions<RoleRadarDbContext> options) : DbContext(options), IDataProtectionKeyContext
{
    /// <summary>ASP.NET Core data-protection keys, so antiforgery tokens and circuits survive redeploys.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    public DbSet<JobListing> Listings => Set<JobListing>();
    public DbSet<RoleInsight> RoleInsights => Set<RoleInsight>();
    public DbSet<IngestionRun> IngestionRuns => Set<IngestionRun>();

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

        b.Entity<IngestionRun>(e => e.ToTable("ingestion_runs"));
        b.Entity<DataProtectionKey>(e => e.ToTable("data_protection_keys"));
    }
}
