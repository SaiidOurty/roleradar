using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using MimeKit;
using RoleRadar.Core;

namespace RoleRadar.Infrastructure.Contact;

/// <summary>Who the contact form sends from (the site's noreply@ mailbox) and to (its inbox).</summary>
public sealed record ContactAddresses(string From, string To);

/// <summary>Sends contact-form mail (#188). <see cref="Addresses"/> is null when the mail settings are missing.</summary>
public interface IContactMailer
{
    ContactAddresses? Addresses { get; }

    Task SendAsync(ContactMail mail, CancellationToken ct);
}

/// <summary>
/// The SMTP settings, read from the environment each time (Coolify sets them at runtime, per the Scentro mail standard):
/// SMTP_HOST, SMTP_PORT, SMTP_SECURE, SMTP_USER, SMTP_PASS, CONTACT_FROM, CONTACT_TO. Null when any is missing.
/// </summary>
public sealed record SmtpSettings(string Host, int Port, bool ImplicitTls, string User, string Password, ContactAddresses Addresses)
{
    public static SmtpSettings? From(IConfiguration config)
    {
        string? Get(string key) => config[key] is { Length: > 0 } v ? v.Trim() : null;
        if (Get("SMTP_HOST") is not { } host || Get("SMTP_USER") is not { } user || Get("SMTP_PASS") is not { } pass ||
            Get("CONTACT_FROM") is not { } from || Get("CONTACT_TO") is not { } to)
            return null;
        var port = int.TryParse(Get("SMTP_PORT"), out var p) && p is > 0 and < 65536 ? p : 465;
        var implicitTls = Get("SMTP_SECURE") is { } secure ? bool.TryParse(secure, out var s) && s : port == 465;
        return new SmtpSettings(host, port, implicitTls, user, pass, new ContactAddresses(from, to));
    }
}

/// <summary>
/// MailKit over port 465 with TLS from the first byte (System.Net.Mail can only upgrade with STARTTLS). One connection
/// per message: the form sends at most a handful an hour.
/// </summary>
public sealed class SmtpContactMailer(IConfiguration config) : IContactMailer
{
    public ContactAddresses? Addresses => SmtpSettings.From(config)?.Addresses;

    public async Task SendAsync(ContactMail mail, CancellationToken ct)
    {
        var settings = SmtpSettings.From(config) ?? throw new InvalidOperationException("Contact mail settings are missing.");
        using var smtp = new SmtpClient();
        await smtp.ConnectAsync(settings.Host, settings.Port,
            settings.ImplicitTls ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls, ct);
        await smtp.AuthenticateAsync(settings.User, settings.Password, ct);
        await smtp.SendAsync(ToMime(mail), ct);
        await smtp.DisconnectAsync(quit: true, ct);
    }

    /// <summary>The message as sent: plain text, UTF-8.</summary>
    public static MimeMessage ToMime(ContactMail mail)
    {
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(mail.FromName, mail.From));
        message.To.Add(MailboxAddress.Parse(mail.To));
        message.ReplyTo.Add(new MailboxAddress(mail.ReplyToName, mail.ReplyTo));
        message.Subject = mail.Subject;
        message.Body = new TextPart("plain") { Text = mail.Body };
        return message;
    }
}
