using System.Text;
using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>What a visitor sends through the contact form (#188). Website is the hidden honeypot field.</summary>
public sealed record ContactRequest(string? Name, string? Email, string? Message, string? Website, string? Page);

/// <summary>The email a contact message becomes: from the site's noreply@ mailbox to its inbox, replies to the visitor.</summary>
public sealed record ContactMail(string FromName, string From, string To, string ReplyToName, string ReplyTo, string Subject, string Body);

/// <summary>
/// The contact form's rules (#188, the Scentro mail standard): field limits, header safety and the email it sends. The
/// visitor's address only ever goes in Reply-To: the site's domain publishes DMARC p=reject, so mail "from" a visitor's
/// own address would bounce.
/// </summary>
public static partial class ContactForm
{
    public const string Brand = SiteIdentity.Name;

    /// <summary>The inbox the form delivers to, shown beside it so people can write directly.</summary>
    public const string Inbox = SiteIdentity.ContactEmail;
    public const int NameMax = 100;
    public const int EmailMax = 200;
    public const int MessageMin = 10;
    public const int MessageMax = 5000;

    /// <summary>Field name to a plain-English error; empty when the message can be sent.</summary>
    public static IReadOnlyDictionary<string, string> Validate(ContactRequest request)
    {
        var errors = new Dictionary<string, string>();
        var name = request.Name?.Trim() ?? "";
        var email = request.Email?.Trim() ?? "";
        var message = request.Message?.Trim() ?? "";

        if (name.Length == 0) errors["name"] = "Please add your name.";
        else if (name.Length > NameMax) errors["name"] = $"Please keep your name to {NameMax} characters.";

        if (email.Length == 0) errors["email"] = "Please add your email address, so we can reply.";
        else if (email.Length > EmailMax || !EmailPattern().IsMatch(email)) errors["email"] = "Please check your email address.";

        if (message.Length < MessageMin) errors["message"] = $"Please write a little more (at least {MessageMin} characters).";
        else if (message.Length > MessageMax) errors["message"] = $"Please keep your message to {MessageMax} characters.";

        return errors;
    }

    /// <summary>A bot filled the hidden field: answer as if sent, send nothing.</summary>
    public static bool IsSpam(ContactRequest request) => !string.IsNullOrWhiteSpace(request.Website);

    /// <summary>A value safe to put in a mail header: control characters (line breaks included) become spaces, runs collapse.</summary>
    public static string HeaderSafe(string? value)
    {
        if (value is null) return "";
        var text = new StringBuilder(value.Length);
        foreach (var c in value) text.Append(char.IsControl(c) ? ' ' : c);
        return Spaces().Replace(text.ToString(), " ").Trim();
    }

    /// <summary>The email for a valid request, sent at <paramref name="at"/>.</summary>
    public static ContactMail Mail(ContactRequest request, string from, string to, DateTimeOffset at)
    {
        var name = HeaderSafe(request.Name);
        var email = HeaderSafe(request.Email);
        var page = HeaderSafe(request.Page);
        var body = $"""
            Name: {name}
            Email: {email}
            Page: {(page.Length == 0 ? "(not known)" : page)}
            Sent: {at.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}

            {request.Message?.Trim().ReplaceLineEndings("\n")}

            --
            Sent from the contact form on roleradar.uk. Reply to this email to answer {name}.
            """.ReplaceLineEndings("\n");
        return new ContactMail(Brand, from, to, name, email, $"[{Brand}] Contact: {name}", body);
    }

    [GeneratedRegex(@"^[^\s@]+@[^\s@]+\.[^\s@]+$")]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@" {2,}")]
    private static partial Regex Spaces();
}
