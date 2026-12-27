namespace RoleRadar.Core;

/// <summary>A CV section: its heading as written (empty for the top), what kind it is, and its lines in reading order.</summary>
public sealed record CvSection(string Heading, CvSectionKind Kind, IReadOnlyList<string> Lines);
