using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Contact;
using RoleRadar.Web;

namespace RoleRadar.Tests;

/// <summary>#188 in the real app: the contact page's form, posted as a browser without JavaScript would post it.</summary>
public sealed partial class ContactPageTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-contact-{Guid.NewGuid():N}.db");
    private readonly RecordingMailer _mailer = new();
    private RealApp _app = null!;
    private HttpClient _browser = null!;

    public async Task InitializeAsync()
    {
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" },
            s => s.AddSingleton<IContactMailer>(_mailer));
        // Keeps the antiforgery cookie, like a browser, and shows redirects rather than following them.
        _browser = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, CookieContainer = new CookieContainer() })
            { BaseAddress = _app.Http.BaseAddress };
    }

    [Fact]
    public async Task The_page_has_the_form_the_inbox_and_a_hidden_trap_field()
    {
        var page = WebUtility.HtmlDecode(await _browser.GetStringAsync("/contact"));

        Assert.Contains("name=\"Input.Name\"", page);
        Assert.Contains("name=\"Input.Email\"", page);
        Assert.Contains("name=\"Input.Message\"", page);
        Assert.Matches("<input(?=[^>]*name=\"Input.Website\")(?=[^>]*tabindex=\"-1\")(?=[^>]*autocomplete=\"off\")", page);
        Assert.Contains("hello@roleradar.uk", page);
        Assert.Contains("aria-live=\"polite\"", page);
    }

    [Fact]
    public async Task A_valid_message_is_sent_once_and_the_page_says_so()
    {
        var response = await PostAsync(name: "Zoë Taylor", email: "zoe@example.com", message: "The pay on this role looks wrong to me.");

        Assert.Equal("/contact?sent=1#write", Redirect(response));
        var mail = Assert.Single(_mailer.Sent);
        Assert.Equal(("noreply@roleradar.uk", "hello@roleradar.uk", "zoe@example.com"), (mail.From, mail.To, mail.ReplyTo));
        Assert.Equal("[Role Radar] Contact: Zoë Taylor", mail.Subject);
        Assert.Contains("Page: /contact", mail.Body);

        var thanks = WebUtility.HtmlDecode(await _browser.GetStringAsync("/contact?sent=1"));
        Assert.Contains("Thanks, your message is on its way.", thanks);
    }

    [Fact]
    public async Task A_message_with_mistakes_shows_each_error_keeps_what_was_typed_and_sends_nothing()
    {
        var response = await PostAsync(name: "", email: "not-an-address", message: "Hi there, can you look at the London roles?", status: HttpStatusCode.OK);

        var page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("Please add your name.", page);
        Assert.Contains("Please check your email address.", page);
        Assert.Contains("Hi there, can you look at the London roles?", page);
        Assert.Contains("aria-invalid=\"true\"", page);
        Assert.Empty(_mailer.Sent);
    }

    [Fact]
    public async Task A_bot_that_fills_the_trap_is_told_it_worked_and_nothing_is_sent()
    {
        var response = await PostAsync(website: "https://spam.example");

        Assert.Equal("/contact?sent=1#write", Redirect(response));
        Assert.Empty(_mailer.Sent);
    }

    [Fact]
    public async Task Without_mail_settings_the_page_points_to_the_inbox_and_keeps_the_message()
    {
        _mailer.Addresses = null;

        var response = await PostAsync(message: "Please add Leeds to the map.", status: HttpStatusCode.OK);

        var page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("Please write to hello@roleradar.uk directly", page);
        Assert.Contains("Please add Leeds to the map.", page);
        Assert.Empty(_mailer.Sent);
    }

    [Fact]
    public async Task When_sending_fails_the_page_says_so_and_keeps_the_message()
    {
        _mailer.Fail = true;

        var response = await PostAsync(message: "The RSS feed has stopped updating.", status: HttpStatusCode.OK);

        var page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("Your message didn't send.", page);
        Assert.Contains("The RSS feed has stopped updating.", page);
    }

    [Fact]
    public async Task The_sixth_message_in_an_hour_from_one_address_is_held_back()
    {
        for (var i = 0; i < ContactRateLimit.PerHour; i++) await PostAsync();

        var response = await PostAsync(status: HttpStatusCode.OK);

        Assert.Contains("a lot of messages from your connection", WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
        Assert.Equal(ContactRateLimit.PerHour, _mailer.Sent.Count);
    }

    /// <summary>Loads the page for its antiforgery token, then posts the form; checks the status it answers with.</summary>
    private async Task<HttpResponseMessage> PostAsync(string name = "Sam Taylor", string email = "sam@example.com",
        string message = "The pay estimate on this role looks too low.", string website = "", HttpStatusCode status = HttpStatusCode.Redirect)
    {
        var page = await _browser.GetStringAsync("/contact");
        var token = AntiforgeryToken().Match(page).Groups[1].Value;
        var response = await _browser.PostAsync("/contact", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["_handler"] = "contact",
            ["__RequestVerificationToken"] = WebUtility.HtmlDecode(token),
            ["Input.Name"] = name,
            ["Input.Email"] = email,
            ["Input.Message"] = message,
            ["Input.Website"] = website,
        }));
        Assert.Equal(status, response.StatusCode);
        return response;
    }

    private static string? Redirect(HttpResponseMessage response) =>
        response.Headers.Location is { IsAbsoluteUri: true } at ? at.PathAndQuery + at.Fragment : response.Headers.Location?.OriginalString;

    [GeneratedRegex("name=\"__RequestVerificationToken\" value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryToken();

    public async Task DisposeAsync()
    {
        _browser.Dispose();
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }

    private sealed class RecordingMailer : IContactMailer
    {
        public List<ContactMail> Sent { get; } = [];
        public bool Fail { get; set; }
        public ContactAddresses? Addresses { get; set; } = new("noreply@roleradar.uk", "hello@roleradar.uk");

        public Task SendAsync(ContactMail mail, CancellationToken ct)
        {
            if (Fail) throw new IOException("The mail server didn't answer.");
            Sent.Add(mail);
            return Task.CompletedTask;
        }
    }
}
