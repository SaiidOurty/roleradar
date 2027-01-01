using System.Net;
using System.Text.Json;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Places;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace RoleRadar.Infrastructure.Sources;

/// <summary>
/// Employers' own Greenhouse job boards (round 4, PR 16): the public Job Board API, which needs no key
/// (https://boards-api.greenhouse.io/v1/boards/{board}/jobs?content=true). Each advert is the employer's own, so it is a
/// direct employer advert, links to the employer's own job page, and is kept only when its location is clearly in the UK.
/// The advert text is read once for signals, like a Reed advert's details, and only a snippet is kept.
/// </summary>
public sealed class GreenhouseJobSource(
    HttpClient http, IOptions<EmployerBoardOptions> options, PlaceReferenceData places, IReadOnlyList<EmployerBoard> boards,
    TimeProvider clock, ILogger<GreenhouseJobSource> log) : IEmployerBoardSource
{
    public JobSource Source => JobSource.Greenhouse;
    public bool IsConfigured => options.Value.Enabled && Boards.Count > 0;
    public IReadOnlyList<EmployerBoard> Boards { get; } = boards.Where(b => b.System == JobSource.Greenhouse).ToList();

    public async Task<BoardRead> ReadAsync(EmployerBoard board, CancellationToken ct)
    {
        var url = $"https://boards-api.greenhouse.io/v1/boards/{Uri.EscapeDataString(board.Board)}/jobs?content=true";
        var listed = new HashSet<string>();
        var page = await JobBoardPage.FetchAsync(http, new HttpRequestMessage(HttpMethod.Get, url),
            root => Parse(root, board, listed, IsUkPlace, clock.GetUtcNow()), log, "Greenhouse", board.Board, ct);
        return page.Listings is null ? BoardRead.Failed(page.Error ?? "unexpected error", page.Retries) : new(page.Listings, listed, page.Retries);
    }

    private bool IsUkPlace(string name) => places.DistrictFor(name) is not null || places.CorrectionFor(name)?.Point is not null;

    /// <summary>The board's UK adverts; every posting's id goes into <paramref name="listed"/>, wherever it is.</summary>
    internal static IReadOnlyList<JobListing> Parse(JsonElement root, EmployerBoard board, ISet<string> listed, Func<string, bool> isUkPlace, DateTimeOffset now)
    {
        var found = new List<JobListing>();
        if (!root.TryGetProperty("jobs", out var jobs) || jobs.ValueKind != JsonValueKind.Array) throw new JsonException("no jobs list");
        foreach (var job in jobs.EnumerateArray())
        {
            var id = job.TryGetProperty("id", out var idValue) ? idValue.ToString() : "";
            if (id.Length == 0) continue;
            var externalId = $"{board.Board}:{id}";
            listed.Add(externalId);

            var location = job.TryGetProperty("location", out var loc) ? loc.Str("name") : null;
            if (EmployerBoardPlace.UkPart(location, isUkPlace) is not { } ukPlace) continue;

            // Greenhouse sends the advert as HTML written out as text ("&lt;p&gt;"): decode it once to get the HTML.
            var html = WebUtility.HtmlDecode(job.Str("content") ?? "");
            var listing = new JobListing
            {
                Source = JobSource.Greenhouse,
                ExternalId = externalId,
                Title = (job.Str("title") ?? "").Trim(),
                Company = board.Employer,
                PosterType = PosterType.DirectEmployer,
                Location = ukPlace,
                Description = SourceText.Clean(html),
                Url = SourceText.SafeUrl(job.Str("absolute_url")),
                PostedAt = Date(job.Str("first_published")) ?? Date(job.Str("updated_at")),
                ExpiresAt = Date(job.Str("application_deadline")),
            };
            // Pay is left unknown: Greenhouse has no pay field, and reading it out of the text is for a later change.
            AdvertText.Apply(listing, new AdvertDetails(null, null, listing.ExpiresAt, null, SourceText.Plain(html), Lines: SourceText.Lines(html)), now);
            found.Add(listing);
        }
        return found;
    }

    /// <summary>
    /// In UTC: Greenhouse writes dates in the employer's time zone ("-05:00"), and PostgreSQL's driver refuses any other
    /// offset, which failed every fetch's save from the first Greenhouse read on (#332).
    /// </summary>
    private static DateTimeOffset? Date(string? text) => DateTimeOffset.TryParse(text, out var d) ? d.ToUniversalTime() : null;
}
