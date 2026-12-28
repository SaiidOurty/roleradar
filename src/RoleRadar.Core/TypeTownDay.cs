namespace RoleRadar.Core;

/// <summary>
/// How many live roles of one job type a town had on a day (round 4, PR 07c), for the /jobs/{type}/in/{town} pages' index
/// rule, as <see cref="TownDay"/> is for town pages. No row means none that day.
/// </summary>
public sealed class TypeTownDay
{
    public DateOnly Day { get; set; }

    /// <summary>A <see cref="JobCategory"/> key.</summary>
    public string Category { get; set; } = "";

    /// <summary>The town's <see cref="JobTown.Slug"/>.</summary>
    public string Town { get; set; } = "";

    public int LiveRoles { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}
