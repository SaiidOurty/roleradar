using System.Text;
using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>
/// A fingerprint of an advert's full text (#215), so two copies of one advert are found as one role whatever town, pay
/// or title each copy carries. The text is lower-cased and stripped of what changes between copies (the advert's own
/// location, pay, dates, reference numbers, links and contact details, and the recruiter's sign-off), then cut into
/// runs of <see cref="ShingleWords"/> words. What is kept is a MinHash signature of those runs: <see cref="Slots"/>
/// numbers, each the smallest hash of any run under one hash function. The share of slots two signatures agree on
/// estimates how much of their text they share (Jaccard similarity), and the advert text can't be rebuilt from it, so
/// full advert text is still never stored.
/// </summary>
public static partial class AdvertFingerprint
{
    /// <summary>How many numbers a signature holds: more is steadier, 128 is within about 3 points at 85%.</summary>
    public const int Slots = 128;

    /// <summary>Words per run: long enough that two different jobs from one template rarely share many.</summary>
    public const int ShingleWords = 4;

    /// <summary>Fewer words than this after cleaning is too little text to tell copies apart: no fingerprint.</summary>
    public const int MinWords = 40;

    /// <summary>The characters a stored signature takes (base64 of <see cref="Slots"/> 4-byte numbers): the column size.</summary>
    public const int MaxStored = (Slots * 4 + 2) / 3 * 4;

    /// <summary>
    /// The stored fingerprint of an advert's full text, or "" when the text is too short to fingerprint (read, but
    /// nothing to compare). <paramref name="location"/> is the advert's own place, removed so copies in other towns match.
    /// </summary>
    public static string Of(string? fullText, string? location)
    {
        var words = Words(fullText, location).ToArray();
        if (words.Length < MinWords) return "";
        var signature = new uint[Slots];
        Array.Fill(signature, uint.MaxValue);
        for (var i = 0; i + ShingleWords <= words.Length; i++)
        {
            var shingle = Fnv(string.Join(' ', words, i, ShingleWords));
            for (var slot = 0; slot < Slots; slot++)
            {
                var h = (uint)(Mix(shingle + (ulong)slot * 0x9E3779B97F4A7C15UL) >> 32);
                if (h < signature[slot]) signature[slot] = h;
            }
        }
        var bytes = new byte[Slots * 4];
        Buffer.BlockCopy(signature, 0, bytes, 0, bytes.Length);
        return Convert.ToBase64String(bytes);
    }

    /// <summary>A stored fingerprint back as its numbers; null when there is none (not read yet, or too short).</summary>
    public static uint[]? Parse(string? stored)
    {
        if (string.IsNullOrEmpty(stored)) return null;
        var bytes = new byte[Slots * 4];
        if (!Convert.TryFromBase64String(stored, bytes, out var written) || written != bytes.Length) return null;
        var signature = new uint[Slots];
        Buffer.BlockCopy(bytes, 0, signature, 0, bytes.Length);
        return signature;
    }

    /// <summary>The estimated share of text two fingerprints have in common, 0 to 1.</summary>
    public static double Similarity(uint[] a, uint[] b)
    {
        var same = 0;
        for (var i = 0; i < Slots; i++) if (a[i] == b[i]) same++;
        return (double)same / Slots;
    }

    /// <summary>The words that are compared: what is left once the parts that change between copies are taken out.</summary>
    internal static List<string> Words(string? fullText, string? location)
    {
        var text = (fullText ?? "").ToLowerInvariant().Replace('’', '\'');
        // Only near the end: "Apply now" in an opening line is part of the advert, not its sign-off.
        if (SignOff().Match(text, text.Length * 3 / 5) is { Success: true } signOff) text = text[..signOff.Index];
        foreach (var pattern in Noise) text = pattern.Replace(text, " ");
        var place = PlaceWords(location);
        return WordPattern().Matches(text).Select(m => m.Value)
            .Where(w => !place.Contains(w) && !char.IsDigit(w[0]))
            .ToList();
    }

    private static HashSet<string> PlaceWords(string? location) =>
        WordPattern().Matches(((location ?? "") + " " + (UkPlace.Name(location) ?? "")).ToLowerInvariant())
            .Select(m => m.Value).Where(w => w.Length > 2 && !PlaceFiller.Contains(w)).ToHashSet();

    private static readonly HashSet<string> PlaceFiller = ["and", "the", "city", "upon", "under"];

    private static readonly Regex[] Noise =
    [
        Url(), Email(), Phone(), Pay(), PayWords(), Date(), Reference(),
    ];

    [GeneratedRegex(@"https?://\S+|www\.\S+")]
    private static partial Regex Url();

    [GeneratedRegex(@"\S+@\S+\.\S+")]
    private static partial Regex Email();

    [GeneratedRegex(@"(?:\+44\s?|\b0)\d[\d ]{8,12}\d\b")]
    private static partial Regex Phone();

    /// <summary>"£45,000", "£45k - £55k", "£30,000 to £37,000", "$500", "450-500 p/d", "up to 60k": a range goes whole.</summary>
    [GeneratedRegex(@"[£$€]\s?\d[\d,.]*\s?k?(?:\s*(?:-|–|to)\s*[£$€]?\s?\d[\d,.]*\s?k?)?|\b\d[\d,.]*\s?k\b|\b\d{2,3}(?:[,.]\d{3})+\b")]
    private static partial Regex Pay();

    [GeneratedRegex(@"\b(?:per (?:annum|day|hour|year|week|month)|p/?[adh]\b|pa\b|doe\b|depending on experience|negotiable|\+ ?benefits)")]
    private static partial Regex PayWords();

    [GeneratedRegex(@"\b\d{1,2}(?:st|nd|rd|th)?\s+(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*(?:\s+\d{4})?\b|\b\d{1,2}[/.-]\d{1,2}[/.-]\d{2,4}\b|\b(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\s+\d{4}\b")]
    private static partial Regex Date();

    /// <summary>"Ref: ABC/1234", "job reference 98765", "(JN -122025-123456)", any word holding 4 or more digits.</summary>
    [GeneratedRegex(@"\b(?:job\s+)?(?:ref(?:erence)?|jn|vacancy\s+(?:no|number|id))\b\.?\s*(?:no\.?|number)?\s*[:#-]?\s*[\w/-]*\d[\w/-]*|\b[\w/-]*\d{4,}[\w/-]*\b")]
    private static partial Regex Reference();

    /// <summary>
    /// The start of the recruiter's sign-off, when it falls in the last two fifths of the advert (everything after it goes): the agency's legal notice, its privacy note, "to
    /// apply..." or "Apply now". It is the same on every advert one agency posts, so it says nothing about the job.
    /// </summary>
    [GeneratedRegex(@"(?:is acting as an employment (?:agency|business)|acts as an employment (?:agency|business)|is an equal opportunit|are an equal opportunit|we are committed to (?:equality|diversity)|by applying (?:for this role|you)|privacy (?:notice|policy)|to apply,? (?:please|click|send)|please apply (?:now|today|online)|apply now\b|click apply\b|if you are interested,? please|please note:? (?:due to|we are unable)|unfortunately,? (?:due to|we are unable)|only successful (?:applicants|candidates))")]
    private static partial Regex SignOff();

    [GeneratedRegex(@"[\p{L}\p{N}][\p{L}\p{N}#+.']*")]
    private static partial Regex WordPattern();

    private static ulong Fnv(string s)
    {
        var hash = 14695981039346656037UL;
        foreach (var b in Encoding.UTF8.GetBytes(s)) hash = (hash ^ b) * 1099511628211UL;
        return hash;
    }

    /// <summary>SplitMix64's finaliser: spreads one 64-bit number over all bits, so each slot is its own hash function.</summary>
    private static ulong Mix(ulong z)
    {
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
}
