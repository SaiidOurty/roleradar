namespace RoleRadar.Core;

/// <summary>A way the CV's text may come out wrong in a recruiter's applicant tracking system (round 3, CV1).</summary>
public enum CvWarning
{
    /// <summary>Text side by side on many lines: columns or a table, which parsers often read across, mixing them.</summary>
    Columns,

    /// <summary>Almost no text: a scan or a picture of a CV, which a parser can't read at all.</summary>
    ImageOnly,

    /// <summary>The same text at the top or bottom of every page: a header or footer, which many parsers skip.</summary>
    HeaderOrFooter,

    /// <summary>No email address or phone number in the text read: they may be in a header, footer, text box or image.</summary>
    NoContactInText,
}
