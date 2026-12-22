namespace RoleRadar.Web;

/// <summary>
/// Sends requests for another address of the site (the sslip address it ran on before roleradar.uk, and www) to the
/// public address, with the same path and query (#122, #124): 301 for GET and HEAD, 308 for anything else so the method is kept.
/// Only the listed hosts are redirected; localhost, internal addresses (Docker's health check) and the public address
/// itself are always served. Without a public address or any listed host, nothing is redirected.
/// </summary>
public sealed class LegacyHostRedirect(Uri? publicUrl, IReadOnlyCollection<string> oldHosts)
{
    private readonly HashSet<string> _hosts = oldHosts
        .Where(h => publicUrl is not null && !string.Equals(h, publicUrl.Host, StringComparison.OrdinalIgnoreCase))
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>The hosts in a comma-separated setting, trimmed, empty entries dropped.</summary>
    public static IReadOnlyList<string> Hosts(string? setting) =>
        (setting ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The redirect for a request, or null to serve it. <paramref name="host"/> may carry a port.</summary>
    public (int Status, string Location)? For(string host, string method, string path, string query)
    {
        if (publicUrl is null || _hosts.Count == 0) return null;
        var name = HostString.FromUriComponent(host).Host;
        if (!_hosts.Contains(name)) return null;
        var status = HttpMethods.IsGet(method) || HttpMethods.IsHead(method)
            ? StatusCodes.Status301MovedPermanently
            : StatusCodes.Status308PermanentRedirect;
        var location = new Uri(publicUrl, (string.IsNullOrEmpty(path) ? "/" : path) + query).AbsoluteUri;
        return (status, location);
    }

    public Task InvokeAsync(HttpContext http, RequestDelegate next)
    {
        var r = http.Request;
        if (For(r.Host.Value ?? "", r.Method, r.Path.Value ?? "/", r.QueryString.Value ?? "") is not { } to) return next(http);
        http.Response.StatusCode = to.Status;
        http.Response.Headers.Location = to.Location;
        return Task.CompletedTask;
    }
}
