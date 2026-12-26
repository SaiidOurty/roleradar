namespace RoleRadar.Core;

/// <summary>
/// Where a role is, as the site and the API name it. A remote role is "Remote (UK)" (#164): the city it was advertised
/// under is usually the agency's office, not where you'd work, so it is kept as secondary detail (the API's
/// <c>advertisedLocation</c>; fix prompt round 2, PR 7).
/// </summary>
public static class RoleLocation
{
    public const string RemoteUk = "Remote (UK)";

    /// <summary>"Remote (UK)" for a remote role, otherwise the place its main advert names.</summary>
    public static string Primary(RoleView role) => RoleQuery.IsRemote(role) ? RemoteUk : role.Cluster.Location;
}
