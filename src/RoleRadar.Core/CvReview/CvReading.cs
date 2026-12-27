namespace RoleRadar.Core;

/// <summary>
/// What a parser sees in a CV (round 3, CV1): the lines in the order they come out, the sections they fall into, and
/// warnings about anything likely to be read wrongly.
/// </summary>
public sealed record CvReading(CvFileKind Kind, int Pages, IReadOnlyList<string> Lines, IReadOnlyList<CvSection> Sections,
    IReadOnlyList<CvWarning> Warnings, int? FirstPageImages = null)
{
    /// <summary>The words read, for a word count.</summary>
    public int Words => Lines.Sum(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);

    /// <summary>The section of this kind, if the CV has one.</summary>
    public CvSection? Section(CvSectionKind kind) => Sections.FirstOrDefault(s => s.Kind == kind);
}
