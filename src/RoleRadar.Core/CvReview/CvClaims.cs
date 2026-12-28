using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>
/// What a CV's words actually claim about a skill (round 4, PR 03). A skill named in a sentence that says you lack it or
/// are learning it ("No experience yet with Azure", "Learning next: Go") isn't claimed; a bullet that is only a list of
/// skills shows them listed, not used in a job; and a few names are read for what they mean on a CV: Azure DevOps is a
/// CI/CD service, not Azure, and using an AI coding assistant (Claude Code, Copilot, ChatGPT, Cursor) isn't AI work.
/// </summary>
public static partial class CvClaims
{
    /// <summary>A bullet naming at least this many skills…</summary>
    public const int KeywordListSkills = 6;

    /// <summary>…with at most this many ordinary linking words ("the", "and", "with") is a keyword list, not a job.</summary>
    public const int KeywordListLinkWords = 1;

    /// <summary>The lines, split into what they claim and what they say is still being learned.</summary>
    public static (IReadOnlyList<string> Claimed, IReadOnlyList<string> Learning) Split(IEnumerable<string> lines)
    {
        var claimed = new List<string>();
        var learning = new List<string>();
        var underLearning = false;
        foreach (var line in lines)
        {
            if (LearningHeader().IsMatch(line.Trim())) { underLearning = true; learning.Add(line); continue; }
            if (underLearning && CvText.HeadingKind(line) is not null) underLearning = false;
            if (underLearning) { learning.Add(line); continue; }
            foreach (var sentence in Sentence().Split(line))
                (Hedged().IsMatch(sentence) ? learning : claimed).Add(Plain(sentence));
        }
        return (claimed, learning);
    }

    /// <summary>The job bullets that claim use: hedged sentences taken out, keyword lists left out.</summary>
    public static IReadOnlyList<string> UsedInJobs(IEnumerable<string> bullets) =>
        Split(bullets.Where(b => !IsKeywordList(b))).Claimed;

    /// <summary>Many skills and hardly any other words: "C# Azure SQL Server REST Git CI/CD".</summary>
    public static bool IsKeywordList(string bullet) =>
        SkillNeeds.Named(Plain(bullet)).Count >= KeywordListSkills && LinkWord().Matches(bullet).Count <= KeywordListLinkWords;

    /// <summary>How many ordinary English linking words a sentence has: real sentences have them, nonsense doesn't.</summary>
    public static int LinkWords(string sentence) => LinkWord().Matches(sentence).Count;

    /// <summary>Names read for what they mean on a CV before skills are named.</summary>
    private static string Plain(string text) => Assistant().Replace(AzureDevOps().Replace(text, "CI/CD"), " ");

    [GeneratedRegex(@"(?<=[.;!?])\s+")]
    private static partial Regex Sentence();

    // "learning" on its own is a hedge, but not inside machine learning, deep learning, e-learning or a learning platform.
    [GeneratedRegex(@"\bno (?:commercial |professional |real |hands-on |work )?experience\b|\bnot yet\b|\b(?:keen|eager|want|wanting|hope|hoping|plan|planning|looking) to learn\b|\brefreshing\b"
        + @"|(?<!machine |deep |e-|reinforcement |self-)\blearning\b(?! (?:management|platform|and development|disabilit|difficult|technolog|portal|system|outcomes))",
        RegexOptions.IgnoreCase)]
    private static partial Regex Hedged();

    // A line that only announces a list of things being learned: "Learning next:", "Currently learning", "Learning".
    [GeneratedRegex(@"^(?:(?:currently|now|also) )?learning(?: next| now| goals| plan)?\s*:?$", RegexOptions.IgnoreCase)]
    private static partial Regex LearningHeader();

    [GeneratedRegex(@"\bazure devops\b", RegexOptions.IgnoreCase)]
    private static partial Regex AzureDevOps();

    [GeneratedRegex(@"\bclaude code\b|\bclaude\.ai\b|\b(?:github )?copilot\b|\bchatgpt\b|\bcursor\b|\bcodex\b|\bwindsurf\b", RegexOptions.IgnoreCase)]
    private static partial Regex Assistant();

    [GeneratedRegex(@"\b(?:the|a|an|and|or|for|with|to|of|in|on|at|by|from|into|using|across|over|as|per|our|my|their|its|which|that|this|while|after|before|so|than)\b", RegexOptions.IgnoreCase)]
    private static partial Regex LinkWord();
}
