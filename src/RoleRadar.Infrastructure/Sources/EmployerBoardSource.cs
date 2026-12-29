using RoleRadar.Core;
using RoleRadar.Infrastructure.Places;

namespace RoleRadar.Infrastructure.Sources;

/// <summary>One employer's board on an applicant tracking system, from the hand-kept list (round 4, PR 16).</summary>
/// <param name="Employer">The employer's name as Role Radar shows it.</param>
/// <param name="Board">The system's id for the board ("monzo").</param>
public sealed record EmployerBoard(string Employer, JobSource System, string Board);

/// <summary>
/// A source that reads whole employer boards, one request per board per run, instead of searching by keyword. It has no
/// searches, so the keyword search answers nothing.
/// </summary>
public interface IEmployerBoardSource : IJobSource
{
    IReadOnlyList<EmployerBoard> Boards { get; }

    /// <summary>
    /// The board's UK tech-type adverts and every external id it listed (for closing adverts it took down); a failed read
    /// has no ids and says why. Never throws for a failed call.
    /// </summary>
    Task<BoardRead> ReadAsync(EmployerBoard board, CancellationToken ct);

    Task<SearchResult> IJobSource.SearchAsync(string keywords, string? location, CancellationToken ct) => Task.FromResult(SearchResult.Empty);
}

/// <param name="Listed">Every external id the board listed, UK or not; null when the read failed.</param>
public sealed record BoardRead(IReadOnlyList<JobListing> Listings, IReadOnlySet<string>? Listed, int Retries = 0, string? Error = null)
{
    public bool Complete => Error is null;

    public static BoardRead Failed(string error, int retries) => new([], null, retries, error);
}

/// <summary>Switches employers' own boards on (round 4, PR 16). Off unless set, so a local copy never calls them.</summary>
public sealed class EmployerBoardOptions
{
    public bool Enabled { get; set; }
}

/// <summary>The hand-kept board list, read once from its embedded file (Sources/Data/employer-boards.csv).</summary>
public static class EmployerBoardList
{
    private const string File = "employer-boards.csv";

    public static IReadOnlyList<EmployerBoard> Load() => Parse(PlaceReferenceData.Resource(File).ReplaceLineEndings("\n").Split('\n'));

    /// <summary>Lines starting with '#' are notes; the first remaining line is the header.</summary>
    public static IReadOnlyList<EmployerBoard> Parse(IEnumerable<string> lines) =>
        Csv.Read(lines.Where(l => l.Length > 0 && !l.StartsWith('#'))).Skip(1)
            .Select(f => new EmployerBoard(f[0], Enum.Parse<JobSource>(f[1]), f[2]))
            .ToList();
}
