namespace RoleRadar.Web;

/// <summary>
/// Browser hardening headers on every response. The CSP allows only this site's own scripts,
/// styles, images and Blazor's WebSocket; inline styles are allowed because Blazor's reconnect
/// UI and some components set style attributes. <see cref="SiteAnalytics"/> adds Google Analytics' origins when analytics is on.
/// </summary>
public static class SecurityHeaders
{
    public const string ContentSecurityPolicy =
        "default-src 'self'; " +
        "script-src 'self'; " +
        "style-src 'self' 'unsafe-inline'; " +
        "img-src 'self' data:; " +
        "font-src 'self'; " +
        "connect-src 'self'; " +
        "object-src 'none'; " +
        "base-uri 'self'; " +
        "form-action 'self'; " +
        "frame-ancestors 'none'";

    /// <summary>
    /// Polaris CMS's admin (#152), passed through from its server with Polaris's own policy: it allows the inline loader
    /// the editor needs, which the site's policy doesn't. Anywhere else an earlier policy is replaced, such as the
    /// frame-ancestors one Blazor sets on its pages.
    /// </summary>
    private static readonly PathString[] PolarisAdmin = ["/studio", "/_polaris"];

    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app, string contentSecurityPolicy) =>
        app.Use(async (context, next) =>
        {
            context.Response.OnStarting(() =>
            {
                var h = context.Response.Headers;
                if (!(IsPolarisAdmin(context.Request.Path) && h.ContainsKey("Content-Security-Policy")))
                    h.ContentSecurityPolicy = contentSecurityPolicy;
                h.XContentTypeOptions = "nosniff";
                h.XFrameOptions = "DENY";
                h["Referrer-Policy"] = "strict-origin-when-cross-origin";
                h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
                h["Cross-Origin-Opener-Policy"] = "same-origin";
                return Task.CompletedTask;
            });
            await next();
        });

    private static bool IsPolarisAdmin(PathString path) => PolarisAdmin.Any(path.StartsWithSegments);
}
