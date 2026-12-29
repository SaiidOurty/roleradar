using System.Text.RegularExpressions;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>#152: the files that run Polaris CMS beside the site agree with each other and with the vendored server.</summary>
public class PolarisDeployTests
{
    private static string Read(params string[] path) => File.ReadAllText(Path.Combine([RepoRoot(), .. path]));

    private static IEnumerable<string> BaseImages(string dockerfile) =>
        Regex.Matches(dockerfile, @"^FROM (\S+)", RegexOptions.Multiline).Select(m => m.Groups[1].Value).Distinct();

    [Fact]
    public void Role_radars_polaris_image_uses_the_vendored_servers_base_image_and_start_command()
    {
        var vendor = Read("vendor", "polaris", "polaris-server", "Dockerfile");
        var ours = Read("polaris", "Dockerfile");

        Assert.Equal(BaseImages(vendor), BaseImages(ours));
        Assert.Contains("CMD [\"node\", \"scripts/start.mjs\"]", ours);
        Assert.Contains("COPY polaris/polaris.config.json /config/polaris.config.json", ours);
    }

    [Fact]
    public void The_site_reaches_polaris_by_its_service_name()
    {
        var compose = Read("docker-compose.coolify.yml");
        var web = Read("deploy", "roleradar-web.env");   // the web app is its own Coolify app (round 4, PR 08)

        // The service name, not a network alias: Coolify rewrites networks and drops aliases (#154).
        Assert.Contains("Polaris__ServerUrl=http://roleradar-polaris:4321", web);
        Assert.Contains("      - coolify", compose);   // the shared network the web app reaches it on
        Assert.Matches(new Regex("^  roleradar-polaris:$", RegexOptions.Multiline), compose);
        Assert.DoesNotContain("aliases:", compose);
        Assert.Contains("\"ServerUrl\": \"http://roleradar-polaris:4321\"", Read("src", "RoleRadar.Web", "appsettings.json"));
        // Both sides take the same key; neither file holds a secret.
        Assert.Contains("Polaris__ContentKey=${POLARIS_CONTENT_KEY}", web);
        Assert.Contains("POLARIS_CONTENT_KEY: ${POLARIS_CONTENT_KEY}", compose);
    }

    [Fact]
    public void Polaris_gets_the_indexnow_key_in_both_compose_files()
    {
        // #156: without INDEXNOW_KEY Polaris never pings IndexNow and serves no key file. Optional, so a missing
        // value leaves the server starting as before.
        Assert.Contains("INDEXNOW_KEY: ${POLARIS_INDEXNOW_KEY:-}", Read("docker-compose.coolify.yml"));
        Assert.Contains("INDEXNOW_KEY: ${POLARIS_INDEXNOW_KEY:-}", Read("docker-compose.yml"));
        Assert.Contains("POLARIS_INDEXNOW_KEY=", Read(".env.example"));
    }

    [Fact]
    public void The_app_image_copies_the_vendored_client_before_restoring()
    {
        var dockerfile = Read("Dockerfile");

        Assert.True(dockerfile.IndexOf("COPY vendor/polaris/Polaris.Cms.Blazor/", StringComparison.Ordinal)
            < dockerfile.IndexOf("RUN dotnet restore", StringComparison.Ordinal));
    }

    [Fact]
    public void Polaris_runs_the_blog_at_the_sites_own_address()
    {
        var config = Read("polaris", "polaris.config.json");

        Assert.Contains("\"url\": \"https://roleradar.uk\"", config);
        Assert.Contains("\"blogPath\": \"/blog\"", config);
        Assert.Contains("\"timeZone\": \"Europe/London\"", config);
    }
}
