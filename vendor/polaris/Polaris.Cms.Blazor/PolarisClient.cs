using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Polaris.Cms.Blazor;

/// <summary>The Polaris server did not answer and there was no earlier answer to fall back on.</summary>
public sealed class PolarisUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Reads published posts. Answers stay in memory for <see cref="PolarisOptions.CacheFor"/>, and an old answer is used
/// when the server is down, so a restart of Polaris does not take the blog offline.
/// </summary>
public sealed class PolarisClient(IHttpClientFactory http, IOptions<PolarisOptions> options, TimeProvider clock, ILogger<PolarisClient> log)
{
    internal const string HttpName = "Polaris";
    private const int MaxEntries = 2000;
    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(5);

    private sealed record Entry(object? Value, DateTimeOffset FreshUntil);

    /// <summary>Swapped for an empty one by Clear(), so an answer asked for before a change cannot be stored after it.</summary>
    private sealed class Store
    {
        public readonly ConcurrentDictionary<string, Entry> Answers = new();
        public readonly ConcurrentDictionary<string, Lazy<Task<object?>>> Running = new();
        public IReadOnlyDictionary<string, Entry> Before = new Dictionary<string, Entry>();
    }

    private Store _store = new();
    private long _downUntil;

    /// <summary>Name, languages and categories of the site.</summary>
    public async Task<SiteInfo> GetSiteAsync() =>
        await GetAsync<SiteInfo>("site") ?? throw new PolarisUnavailableException("The Polaris server sent no site settings.");

    /// <summary>A page of posts, newest first. Null when the language or category does not exist.</summary>
    public Task<PostPage?> GetPostsAsync(string? language = null, string? category = null, string? tag = null, int page = 1, int? pageSize = null) =>
        GetAsync<PostPage>("posts" + Query(("lang", language), ("category", category), ("tag", tag), ("page", page > 1 ? page.ToString() : null), ("pageSize", pageSize?.ToString())));

    /// <summary>One published post, or null.</summary>
    public Task<Post?> GetPostAsync(string slug, string? language = null) => GetAsync<Post>("post" + Query(("lang", language), ("slug", slug)));

    /// <summary>The language whose blog holds this address; the first language for any other page.</summary>
    public async Task<SiteLanguage> GetLanguageAsync(string? codeOrPath = null)
    {
        var site = await GetSiteAsync();
        return site.Languages.FirstOrDefault(l => l.Code == codeOrPath)
            ?? site.Languages.Where(l => codeOrPath is not null && (IsUnder(codeOrPath, l.BlogPath) || IsUnder(codeOrPath, l.CategoryPath))).MaxBy(l => l.BlogPath.Length)
            ?? site.Languages[0];
    }

    /// <summary>Forget everything in memory, so the next visitor sees the newest content. Runs by itself after a change in the admin.</summary>
    public void Clear()
    {
        // The old answers stay at hand in case the server is down when they are next needed.
        var before = new Dictionary<string, Entry>(_store.Before);
        foreach (var (key, entry) in _store.Answers) before[key] = entry;
        _store = new Store { Before = before.Count > MaxEntries ? new Dictionary<string, Entry>() : before };
    }

    /// <summary>The redirect for an address that was not found. Never cached: the server counts these visits.</summary>
    internal async Task<Resolved?> ResolveAsync(string pathAndQuery, string? referer)
    {
        if (IsDown) return null;
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "api/content/resolve" + Query(("path", pathAndQuery)));
            if (!string.IsNullOrEmpty(referer)) request.Headers.TryAddWithoutValidation("X-Original-Referer", referer);
            using var response = await http.CreateClient(HttpName).SendAsync(request, stop.Token);
            return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<Resolved>(stop.Token) : null;
        }
        catch (Exception e) when (IsOutage(e))
        {
            MarkDown();
            return null;
        }
    }

    internal static bool IsUnder(string path, string folder) =>
        path.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && (path.Length == folder.Length || path[folder.Length] == '/');

    private bool IsDown => clock.GetUtcNow().UtcTicks < Interlocked.Read(ref _downUntil);
    private void MarkDown() => Interlocked.Exchange(ref _downUntil, (clock.GetUtcNow() + RetryAfter).UtcTicks);
    private static bool IsOutage(Exception e) => e is HttpRequestException or OperationCanceledException or JsonException;

    private async Task<T?> GetAsync<T>(string what) where T : class
    {
        var store = _store;
        if (store.Answers.TryGetValue(what, out var known) && clock.GetUtcNow() < known.FreshUntil) return (T?)known.Value;
        try
        {
            if (IsDown) throw new PolarisUnavailableException("The Polaris server did not answer a moment ago.");
            // Visitors who ask for the same thing at the same time share one request.
            var running = store.Running.GetOrAdd(what, key => new Lazy<Task<object?>>(() => FetchAsync<T>(store, key)));
            return (T?)await running.Value;
        }
        catch (PolarisUnavailableException) when (known is not null || store.Before.TryGetValue(what, out known))
        {
            return (T?)known.Value;
        }
    }

    private async Task<object?> FetchAsync<T>(Store store, string what) where T : class
    {
        try
        {
            using var response = await http.CreateClient(HttpName).GetAsync("api/content/" + what);
            T? value = null;
            if (response.StatusCode != HttpStatusCode.NotFound)
            {
                response.EnsureSuccessStatusCode();
                value = await response.Content.ReadFromJsonAsync<T>();
            }
            if (store.Answers.Count >= MaxEntries) store.Answers.Clear();
            store.Answers[what] = new Entry(value, clock.GetUtcNow() + options.Value.CacheFor);
            return value;
        }
        catch (Exception e) when (IsOutage(e))
        {
            MarkDown();
            log.LogWarning("The Polaris server at {Server} did not answer: {Reason}", options.Value.ServerUrl, e.Message);
            throw new PolarisUnavailableException("The Polaris server did not answer.", e);
        }
        finally
        {
            store.Running.TryRemove(what, out _);
        }
    }

    private static string Query(params (string Key, string? Value)[] parts)
    {
        var used = parts.Where(p => !string.IsNullOrEmpty(p.Value)).Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value!)}").ToArray();
        return used.Length == 0 ? "" : "?" + string.Join('&', used);
    }
}
