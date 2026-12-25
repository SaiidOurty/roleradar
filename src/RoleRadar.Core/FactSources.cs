namespace RoleRadar.Core;

/// <summary>Where a fact about a role came from, so the API can say how far to trust it.</summary>
public enum FactSource
{
    /// <summary>Nothing says: shown as "Unknown", never guessed.</summary>
    Unknown,

    /// <summary>The advert's title, place or job-board search snippet.</summary>
    Listing,

    /// <summary>Rules reading the full advert text, when its details were fetched (#162, #163).</summary>
    Advert,

    /// <summary>The full advert has been read but names no known skill.</summary>
    NoneFound,

    /// <summary>No advert of the role has been read yet: skills can't be known until one is.</summary>
    NotRead,
}

/// <summary>
/// Where a role's work mode, seniority and skills came from. Every value is read by rules (no AI): from the title or
/// snippet when they say, else from the full advert text, else unknown.
/// </summary>
public sealed record RoleFactSources(FactSource WorkMode, FactSource Seniority, FactSource Skills)
{
    public static RoleFactSources For(RoleCluster role) => new(
        role.Arrangement.Mode == Core.WorkMode.Unknown ? FactSource.Unknown
        : role.Listings.Any(l => WorkArrangements.ListingMode(l) == role.Arrangement.Mode) ? FactSource.Listing
        : FactSource.Advert,
        role.Seniority == Core.Seniority.Unknown ? FactSource.Unknown
        : SeniorityClassifier.FromTitle(role.Title) != Core.Seniority.Unknown ? FactSource.Listing
        : FactSource.Advert,
        SkillNeeds.For(role).Any ? FactSource.Advert
        : role.Listings.Any(l => l.SkillNeeds is not null) ? FactSource.NoneFound
        : FactSource.NotRead);
}
