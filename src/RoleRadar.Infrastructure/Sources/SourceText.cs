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

    /// <summary>Only absolute http(s) links from a job board are kept; anything else (javascript:, data:, relative) is dropped.</summary>
    public static string SafeUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp)
            ? u.AbsoluteUri
            : "";

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
