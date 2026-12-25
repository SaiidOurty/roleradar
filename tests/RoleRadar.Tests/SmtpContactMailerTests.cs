using Microsoft.Extensions.Configuration;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Contact;

namespace RoleRadar.Tests;

/// <summary>#188: the contact form's SMTP settings come from the environment, and the message has the right headers.</summary>
public class SmtpContactMailerTests
{
    private static readonly Dictionary<string, string?> Full = new()
    {
        ["SMTP_HOST"] = "mail.plantalong.com", ["SMTP_PORT"] = "465", ["SMTP_SECURE"] = "true",
        ["SMTP_USER"] = "noreply@roleradar.uk", ["SMTP_PASS"] = "secret",
        ["CONTACT_FROM"] = "noreply@roleradar.uk", ["CONTACT_TO"] = "hello@roleradar.uk",
    };

    private static IConfiguration Config(Dictionary<string, string?> values) => new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    [Fact]
    public void The_standard_settings_give_port_465_with_tls_from_the_start()
    {
        var settings = SmtpSettings.From(Config(Full))!;

        Assert.Equal(("mail.plantalong.com", 465, true), (settings.Host, settings.Port, settings.ImplicitTls));
        Assert.Equal(new ContactAddresses("noreply@roleradar.uk", "hello@roleradar.uk"), settings.Addresses);
    }

    [Theory]
    [InlineData("SMTP_HOST")]
    [InlineData("SMTP_USER")]
    [InlineData("SMTP_PASS")]
    [InlineData("CONTACT_FROM")]
    [InlineData("CONTACT_TO")]
    public void Any_missing_setting_means_not_configured(string key)
    {
        var values = new Dictionary<string, string?>(Full) { [key] = "" };

        Assert.Null(SmtpSettings.From(Config(values)));
        Assert.Null(new SmtpContactMailer(Config(values)).Addresses);
    }

    [Fact]
    public void Settings_are_read_each_time_so_a_runtime_change_takes_effect()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
        var mailer = new SmtpContactMailer(config);
        Assert.Null(mailer.Addresses);

        foreach (var (k, v) in Full) config[k] = v;

        Assert.Equal("hello@roleradar.uk", mailer.Addresses!.To);
    }

    [Fact]
    public void Port_587_without_secure_uses_starttls()
    {
        var values = new Dictionary<string, string?>(Full) { ["SMTP_PORT"] = "587", ["SMTP_SECURE"] = null };

        Assert.False(SmtpSettings.From(Config(values))!.ImplicitTls);
    }

    [Fact]
    public void The_message_is_from_noreply_to_the_inbox_with_the_visitor_as_reply_to()
    {
        var mail = ContactForm.Mail(new ContactRequest("Zoë Taylor", "zoe@example.com", "Hello, the map is lovely.", null, "/contact"),
            "noreply@roleradar.uk", "hello@roleradar.uk", DateTimeOffset.UnixEpoch);

        var mime = SmtpContactMailer.ToMime(mail);

        Assert.Equal("\"Role Radar\" <noreply@roleradar.uk>", mime.From.ToString());
        Assert.Equal("hello@roleradar.uk", mime.To.ToString());
        Assert.Equal("\"Zoë Taylor\" <zoe@example.com>", mime.ReplyTo.ToString());
        Assert.Equal("[Role Radar] Contact: Zoë Taylor", mime.Subject);
        Assert.Contains("Hello, the map is lovely.", mime.TextBody);
    }
}
