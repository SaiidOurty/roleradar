namespace RoleRadar.Core;

/// <summary>Where a CV's text came from: a PDF read by pdf.js, a DOCX read by mammoth.js, or text pasted in.</summary>
public enum CvFileKind { Pdf, Docx, Pasted }

/// <summary>
/// One run of text as the browser read it from a CV (round 3, CV1). A PDF gives its position on the page, in points from
/// the top left; a DOCX or a paste gives one item per paragraph, one after another down page 1.
/// </summary>
public sealed record CvTextItem(string Text, double X, double Y, double Width, double Height, int Page, bool Bold = false);

/// <summary>
/// A CV's text as the browser read it: never the file itself, and never stored (round 3, CV1).
/// <paramref name="PageWidth"/> and <paramref name="PageHeight"/> are in points (A4 is 595 by 842); 0 when unknown.
/// <paramref name="FirstPageImages"/> is how many pictures page 1 has (CV2: a photo); null when unknown, as for a paste.
/// </summary>
public sealed record CvFile(CvFileKind Kind, int Pages, double PageWidth, double PageHeight, IReadOnlyList<CvTextItem> Items,
    int? FirstPageImages = null)
{
    /// <summary>Text pasted in, one item per line.</summary>
    public static CvFile Pasted(string text) => new(CvFileKind.Pasted, 1, 0, 0,
        (text ?? "").Replace("\r", "").Split('\n').Select((line, i) => new CvTextItem(line.Trim(), 0, i * 14, 0, 12, 1))
            .Where(i => i.Text.Length > 0).ToList());
}
