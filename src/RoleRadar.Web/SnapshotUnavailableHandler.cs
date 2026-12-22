using Microsoft.AspNetCore.Diagnostics;
using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Web;

/// <summary>
/// Turns <see cref="SnapshotUnavailableException"/> (no analysis yet, and the last rebuild failed moments ago) into
/// "temporarily unavailable": 503 with Retry-After. The API and RSS get a short answer here; a page request goes on to
/// the error page, which <see cref="StatusFor"/> makes a 503 and which says the same. Any other error is left alone.
/// </summary>
public sealed class SnapshotUnavailableHandler(TimeProvider clock) : IExceptionHandler
{
    private const string Message = "Role Radar is temporarily unavailable: the job market analysis can't be built just now. Try again shortly.";

    /// <summary>The status the error page answers with: 503 for this case, otherwise the usual 500.</summary>
    public static int StatusFor(Exception error) =>
        error is SnapshotUnavailableException ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status500InternalServerError;

    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception error, CancellationToken ct)
    {
        if (error is not SnapshotUnavailableException unavailable) return false;

        var wait = Math.Max(1, (int)Math.Ceiling((unavailable.RetryAt - clock.GetUtcNow()).TotalSeconds));
        http.Response.Headers.RetryAfter = wait.ToString(System.Globalization.CultureInfo.InvariantCulture);
        // The path asked for: by now the request's own path may already be the error page's.
        PathString path = http.Features.Get<IExceptionHandlerPathFeature>()?.Path ?? http.Request.Path;
        if (path.StartsWithSegments("/api"))
        {
            http.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await Results.Problem(Message, statusCode: StatusCodes.Status503ServiceUnavailable).ExecuteAsync(http);
            return true;
        }
        if (path.StartsWithSegments("/feed.xml") || path.StartsWithSegments("/sitemap.xml"))
        {
            http.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            http.Response.ContentType = "text/plain; charset=utf-8";   // a feed reader or crawler shows it as text, not as broken XML
            await http.Response.WriteAsync(Message, ct);
            return true;
        }
        return false;   // a page: the error page shows it, with the 503 from StatusFor and this Retry-After
    }
}
