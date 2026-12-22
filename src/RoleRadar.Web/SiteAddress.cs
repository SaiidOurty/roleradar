using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Web;

/// <summary>
/// The site's own address for absolute links (the feed, canonicals, share tags): the configured public https address
/// (`RoleRadar:PublicUrl`), or failing that the request's own, which a client controls through the Host header.
/// </summary>
public static class SiteAddress
{
    public static Uri Root(string? publicUrl, Uri requestRoot) =>
        Uri.TryCreate(publicUrl?.TrimEnd('/') + "/", UriKind.Absolute, out var configured) && configured.Scheme == Uri.UriSchemeHttps
            ? configured
            : requestRoot;

    public static Uri Root(RoleRadarOptions options, HttpRequest request) =>
        Root(options.PublicUrl, new Uri($"{request.Scheme}://{request.Host}{request.PathBase}/"));

    /// <summary>A page's absolute address: the root and the path, never a query (#126).</summary>
    public static string Canonical(Uri root, string path) => new Uri(root, path.TrimStart('/')).AbsoluteUri;
}
