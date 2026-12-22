using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>#142: production sends http:// to https:// permanently, through Traefik labels on the web service.</summary>
public class HttpsRedirectLabelsTests
{
    private static readonly string Compose = File.ReadAllText(Path.Combine(RepoRoot(), "docker-compose.coolify.yml"));

    [Fact]
    public void The_http_router_redirects_the_public_hosts_permanently_without_reaching_the_app()
    {
        Assert.Contains("traefik.http.middlewares.roleradar-https-permanent.redirectscheme.scheme=https", Compose);
        Assert.Contains("traefik.http.middlewares.roleradar-https-permanent.redirectscheme.permanent=true", Compose);
        Assert.Contains("traefik.http.routers.roleradar-http-permanent.entrypoints=http\n", Compose);
        Assert.Contains("traefik.http.routers.roleradar-http-permanent.rule=Host(`roleradar.uk`) || Host(`www.roleradar.uk`)", Compose);
        Assert.Contains("traefik.http.routers.roleradar-http-permanent.middlewares=roleradar-https-permanent", Compose);
        Assert.Contains("traefik.http.routers.roleradar-http-permanent.service=noop@internal", Compose);
    }

    [Fact]
    public void Only_new_names_are_used_so_coolifys_own_labels_are_untouched()
    {
        var labels = Compose.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("- traefik.", StringComparison.Ordinal)).ToList();

        Assert.NotEmpty(labels);
        Assert.All(labels, l => Assert.Contains("roleradar-", l));
    }
}
