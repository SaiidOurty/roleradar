using System.Net;
using System.Text.RegularExpressions;

namespace RoleRadar.Infrastructure.Sources;

internal static partial class SourceText
{
    public const int SnippetLength = 500;

/// <summary>Plain text cut to a snippet: what is stored and shown for an advert.</summary>
    public static string Clean(string? html)
    {
        var text = Plain(html);
        return text.Length <= SnippetLength ? text : text[..SnippetLength].TrimEnd() + "…";
    }

    /// <summary>The whole text with tags and extra spaces removed, for checks that read a full advert once.</summary>
    public static string Plain(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return "";
        var text = WebUtility.HtmlDecode(Tags().Replace(html, " "));
        return Spaces().Replace(text, " ").Trim();
    }

    /// <summary>
    /// The whole text keeping its layout (#162): one paragraph, heading or list item per line, list items starting "- ",
    /// spaces tidied within each line and blank lines dropped. For readers that need to know which heading a line sits
    /// under; like <see cref="Plain"/>, read once and never stored.
    /// </summary>
    public static string Lines(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return "";
        var headed = LeadingBold().Replace(html, m => m.Groups["open"].Value + "\n" + m.Groups["text"].Value + "\n");
        var marked = ListItem().Replace(BlockEnd().Replace(headed, "\n"), "\n- ");
        var text = WebUtility.HtmlDecode(Tags().Replace(marked, " "));
        return string.Join('\n', text.Split('\n').Select(l => Spaces().Replace(l, " ").Trim()).Where(l => l.Length > 0 && l != "-"));
    }

    /// <summary>
    /// Text cut to at most <paramref name="maxLength"/> characters, ending "…" when anything was cut. Never splits a
    /// two-part character such as an emoji: half of one is invalid text that PostgreSQL refuses to store.
    /// </summary>
    public static string Fit(string text, int maxLength)
    {
        if (text.Length <= maxLength) return text;
        var keep = maxLength - 1;
        if (char.IsHighSurrogate(text[keep - 1])) keep--;
        return text[..keep].TrimEnd() + "…";
    }

    /// <summary>Only absolute http(s) links from a job board are kept; anything else (javascript:, data:, relative) is dropped.</summary>
    public static string SafeUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp)
            ? u.AbsoluteUri
            : "";

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"<br\s*/?>|</(p|li|ul|ol|h[1-6]|div|tr)\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockEnd();

    /// <summary>
    /// Bold text opening a block, which adverts use as a heading even when the text runs straight on
    /// ("&lt;strong&gt;Skills &amp; Experience&lt;/strong&gt;We're looking for").
    /// </summary>
    [GeneratedRegex(@"(?<open>^|<p\b[^>]*>|</p>|</ul>|</ol>|</div>|</h[1-6]>|<br\s*/?>)\s*<(?<tag>strong|b)>(?<text>[^<]{1,80})</\k<tag>>", RegexOptions.IgnoreCase)]
    private static partial Regex LeadingBold();

    [GeneratedRegex(@"<li\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex ListItem();
}
