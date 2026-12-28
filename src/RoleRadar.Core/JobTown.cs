namespace RoleRadar.Core;

/// <summary>
/// A town with a /jobs/in/{slug} page (round 4, PR 07b): one UK council district, or the 33 London boroughs as one London.
/// <paramref name="Centre"/> is the district's centre (for London, the City of London's), from the ONS list.
/// </summary>
public sealed record JobTown(string Slug, string Name, GeoPoint Centre);
