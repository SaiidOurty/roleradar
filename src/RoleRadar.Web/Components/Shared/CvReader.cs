using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.JSInterop;
using RoleRadar.Core;

namespace RoleRadar.Web.Components.Shared;

/// <summary>
/// Gets a CV's text from the browser (round 3, CV1): <c>js/cv.js</c> reads the file there with pdf.js or mammoth.js and
/// sends only its text runs, as a stream (past Blazor's 32 KB message limit). Nothing here stores or logs the text.
/// </summary>
public sealed class CvReader(IJSRuntime js) : IAsyncDisposable
{
    /// <summary>The most text read from the browser: a six-page CV is far smaller.</summary>
    public const long MaxBytes = 3 * 1024 * 1024;

    /// <summary>The most text runs kept, and the longest run.</summary>
    public const int MaxItems = 20_000, MaxItemLength = 2_000;

    /// <summary>PDF pages read, as <c>MaxPages</c> in js/cv.js: a UK CV is usually two.</summary>
    public const int MaxPages = 6;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private IJSObjectReference? _module;

    /// <summary>The file chosen in the input, read in the browser; or a message saying why it couldn't be.</summary>
    public async Task<(CvFile? File, string? Error)> ReadAsync(object input, CancellationToken ct = default)
    {
        _module ??= await js.InvokeAsync<IJSObjectReference>("import", ct, "./js/cv.js");
        var stream = await _module.InvokeAsync<IJSStreamReference>("read", ct, input);
        await using var data = await stream.OpenReadStreamAsync(MaxBytes, ct);
        var sent = await JsonSerializer.DeserializeAsync<Sent>(data, Json, ct);
        if (sent?.Error is { } error) return (null, error);
        if (sent?.Kind is not { } kind || sent.Items is null) return (null, "That file couldn't be read.");
        var items = sent.Items.Take(MaxItems)
            .Select(i => i with { Text = i.Text.Length > MaxItemLength ? i.Text[..MaxItemLength] : i.Text }).ToList();
        return (new CvFile(kind, Math.Max(1, sent.Pages), sent.PageWidth, sent.PageHeight, items, sent.FirstPageImages), null);
    }

    private sealed record Sent(string? Error, CvFileKind? Kind, int Pages, double PageWidth, double PageHeight, List<CvTextItem>? Items,
        int? FirstPageImages);

    public async ValueTask DisposeAsync()
    {
        if (_module is not null)
        {
            try { await _module.DisposeAsync(); } catch (JSDisconnectedException) { }
        }
    }
}
