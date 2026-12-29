using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// #142: production sends http:// to https:// permanently, through Traefik labels on the web app. Since round 4, PR 08 the
/// web app is its own Coolify app and the labels live in Coolify; deploy/roleradar-web.labels is their record.
/// </summary>
public class HttpsRedirectLabelsTests
{
    private static readonly string Compose = File.ReadAllText(Path.Combine(RepoRoot(), "deploy", "roleradar-web.labels"));

    [Fact]
    public void The_http_router_redirects_the_public_hosts_permanently_without_reaching_the_app()
    {
        Assert.Contains("traefik.http.middlewares.roleradar-web-https-permanent.redirectscheme.scheme=https", Compose);
        Assert.Contains("traefik.http.middlewares.roleradar-web-https-permanent.redirectscheme.permanent=true", Compose);
        Assert.Contains("traefik.http.routers.roleradar-web-http-permanent.entrypoints=http\n", Compose);
        Assert.Contains("traefik.http.routers.roleradar-web-http-permanent.rule=Host(`roleradar.uk`) || Host(`www.roleradar.uk`)", Compose);
        Assert.Contains("traefik.http.routers.roleradar-web-http-permanent.middlewares=roleradar-web-https-permanent", Compose);
        Assert.Contains("traefik.http.routers.roleradar-web-http-permanent.service=noop@internal", Compose);
    }

    [Fact]
    public void A_request_that_meets_a_closing_copy_is_sent_again()
    {
        Assert.Contains("traefik.http.middlewares.roleradar-retry.retry.attempts=3", Compose);   // round 4, PR 08
    }

    [Fact]
    public void The_compose_app_no_longer_runs_the_web_app()
    {
        var compose = File.ReadAllText(Path.Combine(RepoRoot(), "docker-compose.coolify.yml"));

        Assert.DoesNotMatch(new System.Text.RegularExpressions.Regex("^  web:$", System.Text.RegularExpressions.RegexOptions.Multiline), compose);
        Assert.DoesNotContain("- traefik.", compose);   // two apps claiming the same routers would clash in Traefik
    }

    [Fact]
    public void Only_new_names_are_used_so_coolifys_own_labels_are_untouched()
    {
        var labels = Compose.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("traefik.", StringComparison.Ordinal)).ToList();

        Assert.NotEmpty(labels);
        Assert.All(labels, l => Assert.Contains("roleradar-", l));
    }
}
