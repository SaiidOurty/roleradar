using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Polaris.Cms.Blazor;

public static class PolarisExtensions
{
    /// <summary>Adds <see cref="PolarisClient"/>. Settings come from the "Polaris" section of the configuration.</summary>
    public static IServiceCollection AddPolaris(this IServiceCollection services, Action<PolarisOptions>? configure = null)
    {
        var options = services.AddOptions<PolarisOptions>().BindConfiguration("Polaris");
        if (configure is not null) options.Configure(configure);
        options
            .Validate(o => Uri.TryCreate(o.ServerUrl, UriKind.Absolute, out var u) && u.Scheme is "http" or "https", "Polaris:ServerUrl must be the address of the Polaris server, for example http://localhost:4321")
            .ValidateOnStart();
        services.AddHttpForwarder();
        services.TryAddSingleton(TimeProvider.System);
        services.AddHttpClient(PolarisClient.HttpName, (sp, http) =>
        {
            var o = sp.GetRequiredService<IOptions<PolarisOptions>>().Value;
            http.BaseAddress = new Uri(o.ServerUrl.TrimEnd('/') + "/");
            http.Timeout = o.Timeout;
            if (!string.IsNullOrEmpty(o.ContentKey)) http.DefaultRequestHeaders.Add("X-Polaris-Key", o.ContentKey);
        });
        services.AddSingleton<PolarisClient>();
        return services;
    }

    /// <summary>
    /// Puts the admin, API, images, RSS, sitemap and redirects on this site. Call it after the error pages
    /// (UseStatusCodePagesWithReExecute) and before UseAuthentication, UseAuthorization and UseAntiforgery.
    /// </summary>
    public static IApplicationBuilder UsePolaris(this IApplicationBuilder app) => app.UseMiddleware<PolarisMiddleware>();
}
