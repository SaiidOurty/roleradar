using System.Net;

namespace RoleRadar.Infrastructure.Sources;

/// <summary>
/// Retries a job-board call that failed for a reason likely to pass: a dropped connection, an attempt with no answer
/// within <see cref="DefaultAttemptTimeout"/>, or 408, 429, 500, 502, 503 or 504. Anything else (400, 401, 403, 404...)
/// is final and returned at once.
/// <list type="bullet">
/// <item>At most <c>maxAttempts</c> sends, waiting 1 s, then 2 s (with jitter) in between, or longer when the board's
/// Retry-After asks; a board asking for more than <c>maxWait</c> isn't waited for, so one board can't stall a poll.</item>
/// <item>Each retry sends a fresh copy of the request (method, address, version, headers, options), never the same
/// message twice, and disposes the failed response first. A request with a body is sent once only.</item>
/// <item>Only this handler's own per-attempt limit counts as a timeout to retry. The caller's token cancelling (the
/// app shutting down, or HttpClient's overall Timeout) stops at once, waits included.</item>
/// </list>
/// The number of retries is left on the original request (<see cref="RetriesOf"/>) for the caller to report.
/// </summary>
public sealed class RetryHandler(
    int maxAttempts = 3,
    TimeSpan? baseDelay = null,
    TimeSpan? attemptTimeout = null,
    TimeSpan? maxWait = null,
    TimeProvider? clock = null) : DelegatingHandler
{
    public static readonly TimeSpan DefaultAttemptTimeout = TimeSpan.FromSeconds(20);
    public static readonly TimeSpan DefaultMaxWait = TimeSpan.FromSeconds(30);

    private static readonly HttpRequestOptionsKey<int> RetriesKey = new("RoleRadar.Retries");

    private static readonly HashSet<HttpStatusCode> Transient =
    [
        HttpStatusCode.RequestTimeout, HttpStatusCode.TooManyRequests, HttpStatusCode.InternalServerError,
        HttpStatusCode.BadGateway, HttpStatusCode.ServiceUnavailable, HttpStatusCode.GatewayTimeout,
    ];

    private readonly int _maxAttempts = Math.Max(1, maxAttempts);
    private readonly TimeSpan _baseDelay = baseDelay ?? TimeSpan.FromSeconds(1);
    private readonly TimeSpan _attemptTimeout = attemptTimeout ?? DefaultAttemptTimeout;
    private readonly TimeSpan _maxWait = maxWait ?? DefaultMaxWait;
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    /// <summary>How many times this request was retried; 0 when the first attempt was final.</summary>
    public static int RetriesOf(HttpRequestMessage request) => request.Options.TryGetValue(RetriesKey, out var retries) ? retries : 0;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var attempts = request.Content is null ? _maxAttempts : 1;
        for (var attempt = 1; ; attempt++)
        {
            var last = attempt == attempts;
            var message = attempt == 1 ? request : Copy(request);
            HttpResponseMessage? response = null;
            try
            {
                using (var attemptLimit = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    attemptLimit.CancelAfter(_attemptTimeout);
                    try
                    {
                        response = await base.SendAsync(message, attemptLimit.Token);
                    }
                    catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
                    {
                        // Our own limit ran out, not the caller's token: a slow board, worth another try.
                        if (last) throw new TimeoutException($"No answer within {_attemptTimeout.TotalSeconds:0.#} s.", ex);
                    }
                    catch (HttpRequestException) when (!last && !ct.IsCancellationRequested)
                    {
                        // The connection failed: try again below.
                    }
                }

                var wait = Backoff(attempt);
                if (response is not null)
                {
                    if (last || !Transient.Contains(response.StatusCode)) return Final(response, request);
                    if (RetryAfter(response) is { } asked)
                    {
                        if (asked > _maxWait) return Final(response, request);
                        if (asked > wait) wait = asked;
                    }
                    response.Dispose();
                    response = null;
                }

                request.Options.Set(RetriesKey, attempt);
                await Task.Delay(wait, _clock, ct);
            }
            finally
            {
                if (!ReferenceEquals(message, request)) message.Dispose();
            }
        }
    }

    /// <summary>The caller sees its own request on the response, whichever copy was sent.</summary>
    private static HttpResponseMessage Final(HttpResponseMessage response, HttpRequestMessage request)
    {
        response.RequestMessage = request;
        return response;
    }

    /// <summary>1 s, 2 s, 4 s... from the base delay, give or take 20% so retries from several calls don't line up.</summary>
    private TimeSpan Backoff(int attempt)
    {
        var delay = _baseDelay * Math.Pow(2, attempt - 1) * (0.8 + 0.4 * Random.Shared.NextDouble());
        return delay < _maxWait ? delay : _maxWait;
    }

    /// <summary>The wait the board asked for, as seconds or as a date; null when it didn't say.</summary>
    private TimeSpan? RetryAfter(HttpResponseMessage response) => response.Headers.RetryAfter switch
    {
        { Delta: { } delta } => delta,
        { Date: { } date } => date - _clock.GetUtcNow() is var left && left > TimeSpan.Zero ? left : TimeSpan.Zero,
        _ => null,
    };

    private static HttpRequestMessage Copy(HttpRequestMessage request)
    {
        var copy = new HttpRequestMessage(request.Method, request.RequestUri) { Version = request.Version, VersionPolicy = request.VersionPolicy };
        foreach (var header in request.Headers) copy.Headers.TryAddWithoutValidation(header.Key, header.Value);
        foreach (var option in request.Options) ((IDictionary<string, object?>)copy.Options)[option.Key] = option.Value;
        return copy;
    }
}
