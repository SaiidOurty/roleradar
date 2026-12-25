using RoleRadar.Infrastructure.Places;

namespace RoleRadar.Web.Places;

/// <summary>
/// Who a visitor's place lookups count against (#63): the client's address for an API or page request (after the
/// forwarded-headers step, so the real client behind the proxy), and a key of its own for each interactive page's
/// circuit, where there is no request to read.
/// </summary>
public static class VisitorKeys
{
    public static VisitorKey For(HttpContext? http) =>
        http?.Connection.RemoteIpAddress is { } ip ? new VisitorKey($"ip:{ip}") : new VisitorKey();

    public static IServiceCollection AddVisitorKeys(this IServiceCollection services) =>
        services.AddHttpContextAccessor().AddScoped(sp => For(sp.GetRequiredService<IHttpContextAccessor>().HttpContext));
}
