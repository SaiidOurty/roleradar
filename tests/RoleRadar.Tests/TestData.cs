using RoleRadar.Core;

namespace RoleRadar.Tests;

internal static class TestData
{
    /// <summary>The repository's root (where RoleRadar.slnx is), for tests that check committed files.</summary>
    public static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "RoleRadar.slnx"))) return dir.FullName;
        throw new InvalidOperationException("RoleRadar.slnx not found above the test output");
    }

    public static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);
    private static int _nextId = 1;

    public const string CloudPlatformAd =
        "Our client, a growing cloud platform business, is looking for a Senior .NET Developer to build " +
        "ASP.NET Core APIs and Blazor front ends. You will work with Azure, SQL Server and Docker in an agile team, " +
        "owning features end to end and mentoring junior engineers.";

    public static JobListing Listing(
        string title = "Senior .NET Developer",
        string company = "Acme Recruitment",
        PosterType poster = PosterType.Agency,
        string location = "Cambridge",
        decimal? min = 60_000, decimal? max = 70_000,
        string? description = null,
        int firstSeenDaysAgo = 3,
        JobSource source = JobSource.Reed,
        string? externalId = null) => new()
    {
        Source = source,
        ExternalId = externalId ?? (_nextId++).ToString(),
        Title = title,
        Company = company,
        PosterType = poster,
        Location = location,
        SalaryMin = min,
        SalaryMax = max,
        Description = description ?? CloudPlatformAd,
        Url = "https://example.test/job",
        FirstSeenAt = Now.AddDays(-firstSeenDaysAgo),
        LastSeenAt = Now,
    };

    /// <summary>
    /// The advert as if its full text had been read for skills (round 4, PR 04): every skill its title and description
    /// name, as essential. Insights, the match and Compare count only adverts read this way.
    /// </summary>
    public static JobListing Read(this JobListing listing)
    {
        listing.SkillNeeds = SkillNeeds.Store(SkillNeeds.Named(listing.Title + "\n" + listing.Description).Select(s => new SkillAsk(s, SkillNeed.Essential)));
        return listing;
    }

    /// <summary>A role made of these adverts, keyed by the first.</summary>
    public static RoleCluster Cluster(params JobListing[] listings) => new() { Key = listings[0].SourceKey, Listings = listings };

    /// <summary>A role made of these adverts with a neutral "likely real" score and no salary estimate.</summary>
    public static RoleView Role(params JobListing[] listings) => Role(Cluster(listings));

    public static RoleView Role(RoleCluster cluster) => new(cluster, new RoleSignal(70, Verdict.LikelyReal, []), null);
}
