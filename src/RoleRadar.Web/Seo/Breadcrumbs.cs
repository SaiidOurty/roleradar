using RoleRadar.Core;
using RoleRadar.Web.Components.Shared;

namespace RoleRadar.Web;

/// <summary>One step of a breadcrumb trail; the current page has no path.</summary>
public sealed record Crumb(string Name, string? Path);

/// <summary>Breadcrumb trails for nested pages (#130), given to search engines as BreadcrumbList through &lt;PageMeta&gt;.</summary>
public static class Breadcrumbs
{
    /// <summary>Roles → {category} roles → the role: the same parent as the page's visible "All … roles" link.</summary>
    public static IReadOnlyList<Crumb> ForRole(RoleCluster role) =>
    [
        new("Roles", "/"),
        new($"{CategoryLinks.NameOf(role.Category)} roles", CategoryLinks.Href("/", role.Category)),
        new(role.Title, null),
    ];

    /// <summary>Roles → {type} jobs, for a /jobs/{type} page (round 4, PR 07a).</summary>
    public static IReadOnlyList<Crumb> ForJobType(JobCategory category) =>
    [
        new("Roles", "/"),
        new($"{category.Name} jobs", null),
    ];
}
