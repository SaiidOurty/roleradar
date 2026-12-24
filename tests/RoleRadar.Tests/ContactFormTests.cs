using RoleRadar.Core;

namespace RoleRadar.Tests;

/// <summary>#188: the contact form's rules, kept pure so every case is checked without a mail server.</summary>
public class ContactFormTests
{
    private static ContactRequest Valid(string? name = "Sam Taylor", string? email = "sam@example.com",
        string? message = "The pay estimate on this role looks too low.", string? website = null, string? page = "/contact") =>
        new(name, email, message, website, page);

    [Fact]
    public void A_complete_message_has_no_errors() => Assert.Empty(ContactForm.Validate(Valid()));

    [Fact]
    public void Missing_fields_each_get_their_own_error()
    {
        var errors = ContactForm.Validate(new ContactRequest(" ", "", null, null, null));

        Assert.Equal(["email", "message", "name"], errors.Keys.Order());
    }

    [Theory]
    [InlineData("not-an-address")]
    [InlineData("two@@example.com")]
    [InlineData("sam@example")]
    [InlineData("sam@example.com\r\nBcc: victim@example.com")]   // header injection is rejected, not cleaned
    [InlineData("sam@exam\nple.com")]
    public void A_bad_email_address_is_rejected(string email) =>
        Assert.True(ContactForm.Validate(Valid(email: email)).ContainsKey("email"));

    [Fact]
    public void Lengths_are_limited()
    {
        Assert.True(ContactForm.Validate(Valid(name: new string('a', ContactForm.NameMax + 1))).ContainsKey("name"));
        Assert.True(ContactForm.Validate(Valid(email: new string('a', ContactForm.EmailMax) + "@x.uk")).ContainsKey("email"));
        Assert.True(ContactForm.Validate(Valid(message: "Too short")).ContainsKey("message"));
        Assert.True(ContactForm.Validate(Valid(message: new string('a', ContactForm.MessageMax + 1))).ContainsKey("message"));
        Assert.Empty(ContactForm.Validate(Valid(name: new string('a', ContactForm.NameMax), message: new string('a', ContactForm.MessageMax))));
    }

    [Fact]
    public void A_filled_honeypot_marks_the_message_as_spam()
    {
        Assert.True(ContactForm.IsSpam(Valid(website: "http://spam.example")));
        Assert.False(ContactForm.IsSpam(Valid(website: "")));
    }

    [Theory]
    [InlineData("Sam\r\nBcc: victim@example.com", "Sam Bcc: victim@example.com")]
    [InlineData("Sam\tTaylor\u0000", "Sam Taylor")]
    [InlineData("  Sam  ", "Sam")]
    [InlineData(null, "")]
    public void Header_values_lose_line_breaks_and_control_characters(string? value, string expected) =>
        Assert.Equal(expected, ContactForm.HeaderSafe(value));

    [Fact]
    public void The_mail_comes_from_noreply_goes_to_the_inbox_and_replies_go_to_the_visitor()
    {
        var at = new DateTimeOffset(2026, 12, 24, 16, 5, 0, TimeSpan.Zero);
        var mail = ContactForm.Mail(Valid(name: "Sam\r\nTaylor"), "noreply@roleradar.uk", "hello@roleradar.uk", at);

        Assert.Equal("Role Radar", mail.FromName);
        Assert.Equal("noreply@roleradar.uk", mail.From);              // never the visitor: DMARC p=reject would bounce it
        Assert.Equal("hello@roleradar.uk", mail.To);
        Assert.Equal("sam@example.com", mail.ReplyTo);
        Assert.Equal("Sam Taylor", mail.ReplyToName);
        Assert.Equal("[Role Radar] Contact: Sam Taylor", mail.Subject);
        Assert.Contains("Name: Sam Taylor", mail.Body);
        Assert.Contains("Email: sam@example.com", mail.Body);
        Assert.Contains("Page: /contact", mail.Body);
        Assert.Contains("Sent: 2026-12-24T16:05:00Z", mail.Body);
        Assert.Contains("The pay estimate on this role looks too low.", mail.Body);
    }

    [Fact]
    public void The_message_keeps_its_own_line_breaks_and_unicode()
    {
        var mail = ContactForm.Mail(Valid(name: "Zoë Łukasz", message: "Line one\nLine two: £50k, Kraków"), "noreply@roleradar.uk", "hello@roleradar.uk", DateTimeOffset.UnixEpoch);

        Assert.Contains("Line one\nLine two: £50k, Kraków", mail.Body);
        Assert.Equal("[Role Radar] Contact: Zoë Łukasz", mail.Subject);
    }
}
