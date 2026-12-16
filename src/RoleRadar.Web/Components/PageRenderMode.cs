using Microsoft.AspNetCore.Components;

namespace RoleRadar.Web.Components;

/// <summary>
/// The render mode the requested page declares (<c>@rendermode</c>); null for a static page. Shared parts of the layout
/// follow it, so a static page stays static (no live connection) and an interactive one gets live shared parts.
/// </summary>
public static class PageRenderMode
{
    public static IComponentRenderMode? Of(HttpContext? http) =>
        http?.GetEndpoint()?.Metadata.GetMetadata<RenderModeAttribute>()?.Mode;
}
