using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Yarp.ReverseProxy.Forwarder;

namespace Polaris.Cms.Blazor;

/// <summary>
/// Puts Polaris on the site's own domain: passes the admin, its API and uploaded images through, serves RSS, the
/// sitemap and the Markdown copies, keeps one spelling of every blog address and answers redirects.
/// </summary>
internal sealed partial class PolarisMiddleware(RequestDelegate next, IHttpForwarder forwarder, PolarisClient client, IOptions<PolarisOptions> options) : IDisposable
{
    private static readonly PathString[] Passed = ["/studio", "/_polaris", "/api/cms", "/api/mcp", "/api/cron", "/media"];
    private static readonly ForwarderRequestConfig Limits = new() { ActivityTimeout = TimeSpan.FromSeconds(100) };

    private readonly HttpMessageInvoker _http = new(new SocketsHttpHandler
    {
        UseProxy = false,
        UseCookies = false,
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.None,
        ConnectTimeout = TimeSpan.FromSeconds(5),
    });

    /// <summary>IndexNow asks for its key at /&lt;key&gt;.txt.</summary>
    [GeneratedRegex("^/[A-Za-z0-9-]{8,128}\\.txt$")]
    private static partial Regex KeyFile();

    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        var path = request.Path;
        if (Passed.Any(p => path.StartsWithSegments(p)))
        {
            await ForwardAsync(context);
            var changes = path.StartsWithSegments("/api/cms") || path.StartsWithSegments("/api/mcp");
            if (changes && HttpMethods.IsPost(request.Method) && context.Response.StatusCode == StatusCodes.Status200OK) client.Clear();
            return;
        }
        // The error page is being drawn for a request that was already looked at.
        var isRead = HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method);
        if (!isRead || context.Features.Get<IStatusCodeReExecuteFeature>() is not null)
        {
            await next(context);
            return;
        }

        if (await BlogAddressAsync(context, path.Value ?? "/")) return;
        // Blazor sends its own not-found page straight away, so the last moment to answer with a redirect instead is
        // when the headers go out.
        var looked = false;
        context.Response.OnStarting(async () =>
        {
            if (!looked && context.Response.StatusCode == StatusCodes.Status404NotFound) await RedirectAsync();
        });
        await next(context);
        if (context.Response.StatusCode != StatusCodes.Status404NotFound || context.Response.HasStarted) return;

        // Only when the site itself has nothing here, so its own sitemap.xml or llms.txt always wins.
        switch (path.Value)
        {
            case "/sitemap.xml": looked = true; await ForwardAsync(context, "/api/content/sitemap.xml"); return;
            case "/llms.txt": looked = true; await ForwardAsync(context, "/api/content/llms.txt"); return;
            case { } file when KeyFile().IsMatch(file): looked = true; await ForwardAsync(context, file); return;
        }
        await RedirectAsync();

        async Task RedirectAsync()
        {
            looked = true;
            var found = await client.ResolveAsync(request.PathBase + path + request.QueryString, request.Headers.Referer);
            if (found is null or { Status: 404 }) return;
            context.Response.StatusCode = found.Status;
            if (found.Location.Length > 0) context.Response.Headers.Location = found.Location;
            context.Response.Headers.CacheControl = "public, max-age=300";
        }
    }

    /// <summary>RSS, Markdown copies and the slash at the end. True when the request has been answered.</summary>
    private async Task<bool> BlogAddressAsync(HttpContext context, string path)
    {
        var isFile = path.EndsWith("/rss.xml", StringComparison.Ordinal) || path.EndsWith(".md", StringComparison.Ordinal);
        if (path == "/" || (!isFile && Path.HasExtension(path))) return false;
        SiteInfo site;
        try
        {
            site = await client.GetSiteAsync();
        }
        catch (PolarisUnavailableException)
        {
            return false;
        }
        var language = site.Languages.FirstOrDefault(l => PolarisClient.IsUnder(path, l.BlogPath) || PolarisClient.IsUnder(path, l.CategoryPath));
        if (language is null) return false;
        var lang = Uri.EscapeDataString(language.Code);
        if (path == language.BlogPath + "/rss.xml")
        {
            await ForwardAsync(context, $"/api/content/rss.xml?lang={lang}");
            return true;
        }
        if (path.EndsWith(".md", StringComparison.Ordinal))
        {
            var slug = path.Length > language.BlogPath.Length + 4 ? path[(language.BlogPath.Length + 1)..^3] : "";
            if (slug.Length == 0 || slug.Contains('/')) return false;
            await ForwardAsync(context, $"/api/content/markdown?lang={lang}&slug={Uri.EscapeDataString(slug)}");
            return true;
        }
        if (path.EndsWith('/') == site.TrailingSlash || Path.HasExtension(path)) return false;
        var right = site.TrailingSlash ? path + "/" : path.TrimEnd('/');
        context.Response.StatusCode = StatusCodes.Status301MovedPermanently;
        context.Response.Headers.Location = context.Request.PathBase.Add(new PathString(right)).ToUriComponent() + context.Request.QueryString;
        return true;
    }

    private async Task ForwardAsync(HttpContext context, string? target = null)
    {
        // Polaris answers for itself: its 401 or 404 must not be replaced by the site's error page.
        if (context.Features.Get<IStatusCodePagesFeature>() is { } pages) pages.Enabled = false;
        context.Response.Clear();
        var error = await forwarder.SendAsync(context, options.Value.ServerUrl.TrimEnd('/'), _http, Limits, new Transformer(target, options.Value.ContentKey), context.RequestAborted);
        if (error == ForwarderError.None || context.Response.HasStarted || context.RequestAborted.IsCancellationRequested) return;
        context.Response.StatusCode = StatusCodes.Status502BadGateway;
        context.Response.ContentType = "text/plain; charset=utf-8";
        await context.Response.WriteAsync("Polaris CMS is not reachable right now. Try again in a minute.", context.RequestAborted);
    }

    public void Dispose() => _http.Dispose();

    private sealed class Transformer(string? target, string? contentKey) : HttpTransformer
    {
        public override async ValueTask TransformRequestAsync(HttpContext context, HttpRequestMessage request, string prefix, CancellationToken stop)
        {
            await base.TransformRequestAsync(context, request, prefix, stop);
            if (target is not null) request.RequestUri = new Uri(prefix + target);
            var headers = request.Headers;
            // The admin compares the browser's Origin with Host, so it has to see the site's own name.
            headers.Host = context.Request.Host.Value;
            // Added at the end, where Polaris reads it: a visitor can only write to the start of this list.
            if (context.Connection.RemoteIpAddress is { } ip) headers.TryAddWithoutValidation("X-Forwarded-For", (ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip).ToString());
            Set("X-Forwarded-Proto", context.Request.Scheme);
            Set("X-Forwarded-Host", context.Request.Host.Value);
            Set("X-Polaris-Key", target is null ? null : contentKey);

            void Set(string name, string? value)
            {
                headers.Remove(name);
                if (!string.IsNullOrEmpty(value)) headers.TryAddWithoutValidation(name, value);
            }
        }
    }
}
